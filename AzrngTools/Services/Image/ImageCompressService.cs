using System.IO;
using Azrng.Core.Results;
using AzrngTools.Models.Image;
using AzrngTools.Utils;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Png;
using SharpImage = SixLabors.ImageSharp.Image;

namespace AzrngTools.Services.Image;

/// <summary>
/// 图片无损压缩内核封装：逐张校验分派、ImageSharp 无损重编码、收益比较、输出目录与避让命名、结果聚合与错误包装。
/// </summary>
public sealed class ImageCompressService : IImageCompressService, ITransientDependency
{
    /// <summary>输出子目录名（每张源图所在目录下创建）。</summary>
    private const string OutputDirectoryName = "compressed";

    public Task<IResultModel<ImageCompressBatchResult>> CompressBatchAsync(
        IReadOnlyList<string> filePaths,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            try
            {
                if (filePaths is null || filePaths.Count == 0)
                {
                    return ImageResultModel.Failure<ImageCompressBatchResult>("请先选择图片");
                }

                var entries = new List<ImageCompressEntry>(filePaths.Count);
                foreach (var filePath in filePaths)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    entries.Add(ProcessOne(filePath));
                }

                var result = Aggregate(entries);
                return ImageResultModel.Success(result, BuildSummaryMessage(result));
            }
            catch (OperationCanceledException)
            {
                return ImageResultModel.Failure<ImageCompressBatchResult>("图片压缩已取消");
            }
            catch (Exception ex)
            {
                var friendlyMessage = BuildFriendlyError("图片压缩失败", ex);
                AppLog.LogError($"{friendlyMessage}\n{ex.GetExceptionAndStack()}");
                return ImageResultModel.Failure<ImageCompressBatchResult>(friendlyMessage);
            }
        }, cancellationToken);
    }

    /// <summary>
    /// 单张处理：分派格式、解码、无损重编码、收益比较、写出与避让命名。异常在本方法内捕获为条目级失败，批量继续。
    /// </summary>
    private static ImageCompressEntry ProcessOne(string filePath)
    {
        var fileName = Path.GetFileName(filePath);

        try
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return Entry(filePath, fileName, string.Empty, ImageCompressStatus.Failed, 0, 0, "无效的文件路径");
            }

            if (!File.Exists(filePath))
            {
                return Entry(filePath, fileName, string.Empty, ImageCompressStatus.Failed, 0, 0, "文件不存在或已被移动");
            }

            var extension = Path.GetExtension(filePath);
            if (IsJpeg(extension))
            {
                // JPEG 无损需重排 Huffman 表，纯托管层（Skia）重编码即有损，违背无损口径，明确跳过。
                var jpegSize = new FileInfo(filePath).Length;
                return Entry(filePath, fileName, string.Empty, ImageCompressStatus.Skipped, jpegSize, jpegSize,
                    "JPEG 不支持无损压缩，已跳过");
            }

            if (!string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase))
            {
                var otherSize = new FileInfo(filePath).Length;
                return Entry(filePath, fileName, string.Empty, ImageCompressStatus.Skipped, otherSize, otherSize,
                    "仅支持 PNG 无损压缩，已跳过");
            }

            var originalBytes = File.ReadAllBytes(filePath);

            // ImageSharp 无损重编码:BestCompression(9 级 deflate)+ 逐行自适应滤镜,
            // 重编码天然丢弃原 ancillary 块与 Exif/Icc 等元数据(像素不变,属无损范畴);保留原始位深避免真 16bit 图有损。
            long compressedLength;
            byte[] encodedBytes;
            try
            {
                using var image = SharpImage.Load(filePath);
                image.Metadata.ExifProfile = null;
                image.Metadata.IccProfile = null;
                var encoder = new PngEncoder
                {
                    CompressionLevel = PngCompressionLevel.BestCompression,
                    FilterMethod = PngFilterMethod.Adaptive,
                };
                using var encodedStream = new MemoryStream();
                image.Save(encodedStream, encoder);
                encodedBytes = encodedStream.ToArray();
                compressedLength = encodedBytes.LongLength;
            }
            catch (UnknownImageFormatException)
            {
                return Entry(filePath, fileName, string.Empty, ImageCompressStatus.Failed, originalBytes.LongLength,
                    originalBytes.LongLength, "无法解码图片，文件可能损坏或格式不受支持");
            }

            // 无收益守卫：未减小（含变大）则不写出，绝不让文件越压越大。
            if (compressedLength >= originalBytes.LongLength)
            {
                return Entry(filePath, fileName, string.Empty, ImageCompressStatus.NoGain, originalBytes.LongLength,
                    originalBytes.LongLength, "重编码后体积未减小，已保留原图");
            }

            var sourceDirectory = Path.GetDirectoryName(filePath) ?? string.Empty;
            var outputDirectory = Path.Combine(sourceDirectory, OutputDirectoryName);
            Directory.CreateDirectory(outputDirectory);
            var outputFilePath = ResolveAvailablePath(outputDirectory, fileName);

            using (var stream = File.Create(outputFilePath))
            {
                stream.Write(encodedBytes, 0, encodedBytes.Length);
            }

            return Entry(filePath, fileName, outputFilePath, ImageCompressStatus.Compressed, originalBytes.LongLength,
                compressedLength, $"压缩完成，节省 {FormatPercent(originalBytes.LongLength, compressedLength)}");
        }
        catch (Exception ex)
        {
            var friendlyMessage = BuildFriendlyError($"图片「{fileName}」处理失败", ex);
            AppLog.LogError($"{friendlyMessage}\n{ex.GetExceptionAndStack()}");
            var knownSize = TryGetFileSize(filePath);
            return Entry(filePath, fileName, string.Empty, ImageCompressStatus.Failed, knownSize, knownSize,
                friendlyMessage);
        }
    }

    /// <summary>同名避让：原名已存在则追加 (1)、(2)… 直到不存在，绝不覆盖既有文件。</summary>
    private static string ResolveAvailablePath(string outputDirectory, string sourceFileName)
    {
        var nameWithoutExtension = Path.GetFileNameWithoutExtension(sourceFileName);
        var extension = Path.GetExtension(sourceFileName);
        var candidate = Path.Combine(outputDirectory, $"{nameWithoutExtension}{extension}");
        var index = 1;
        while (File.Exists(candidate))
        {
            candidate = Path.Combine(outputDirectory, $"{nameWithoutExtension}({index}){extension}");
            index++;
        }

        return candidate;
    }

    private static ImageCompressBatchResult Aggregate(List<ImageCompressEntry> entries)
    {
        var compressedCount = entries.Count(e => e.Status == ImageCompressStatus.Compressed);
        var skippedCount = entries.Count(e => e.Status == ImageCompressStatus.Skipped);
        var failedCount = entries.Count(e => e.Status == ImageCompressStatus.Failed);
        var savedBytes = entries
            .Where(e => e.Status == ImageCompressStatus.Compressed)
            .Sum(e => e.OriginalBytes - e.CompressedBytes);

        return new ImageCompressBatchResult(entries, compressedCount, skippedCount, failedCount, savedBytes);
    }

    private static string BuildSummaryMessage(ImageCompressBatchResult result)
    {
        return $"压缩完成：成功 {result.CompressedCount} 张" +
               $"，跳过 {result.SkippedCount} 张" +
               $"，失败 {result.FailedCount} 张" +
               $"，合计节省 {PerfLogScope.DescribeSize(result.SavedBytes)}";
    }

    private static ImageCompressEntry Entry(
        string sourceFilePath,
        string fileName,
        string outputFilePath,
        ImageCompressStatus status,
        long originalBytes,
        long compressedBytes,
        string message)
    {
        return new ImageCompressEntry(sourceFilePath, fileName, outputFilePath, status, originalBytes, compressedBytes,
            message);
    }

    private static bool IsJpeg(string extension)
    {
        return string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase)
               || string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase);
    }

    private static long TryGetFileSize(string filePath)
    {
        try
        {
            return File.Exists(filePath) ? new FileInfo(filePath).Length : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static string FormatPercent(long original, long compressed)
    {
        if (original <= 0)
        {
            return "0%";
        }

        var ratio = (original - compressed) * 100d / original;
        return $"{ratio:F1}%";
    }

    private static string BuildFriendlyError(string prefix, Exception exception)
    {
        if (exception is UnauthorizedAccessException)
        {
            return $"{prefix}：没有访问文件或目录的权限";
        }

        if (exception is IOException)
        {
            return $"{prefix}：文件读写失败，请确认文件未被占用且路径有效";
        }

        var message = exception.Message;
        if (string.IsNullOrWhiteSpace(message))
        {
            return $"{prefix}：处理失败，可能是图片格式不兼容或文件损坏";
        }

        return $"{prefix}：{message}";
    }
}
