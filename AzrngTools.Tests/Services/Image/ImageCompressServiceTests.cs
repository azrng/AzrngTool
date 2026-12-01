using System.Text;
using AzrngTools.Models.Image;
using AzrngTools.Services.Image;
using SkiaSharp;
using Xunit;

namespace AzrngTools.Tests.Services.Image;

/// <summary>
/// 图片无损压缩服务测试：无损性、无收益守卫、JPEG 跳过、同名避让、失败隔离。
/// </summary>
public sealed class ImageCompressServiceTests : IDisposable
{
    private readonly string _testRoot;

    public ImageCompressServiceTests()
    {
        _testRoot = Path.Combine(Path.GetTempPath(), "AzrngImageCompressTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_testRoot))
            {
                Directory.Delete(_testRoot, true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>用 Skia 生成确定性位图，编码为 PNG 并可插入一个 tEXt 元数据块（仅增体积，不影响显示像素）。</summary>
    private string CreatePngWithMetadata(string fileName, int width, int height, int extraMetadataBytes)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        try
        {
            for (var y = 0; y < height; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var b = (byte)((x * 7 + y * 13) & 0xFF);
                    var g = (byte)((x * 3 + y * 5) & 0xFF);
                    var r = (byte)((x * 11 + y) & 0xFF);
                    bitmap.SetPixel(x, y, new SKColor(r, g, b, 255));
                }
            }

            using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
            var pngBytes = data.ToArray();

            var target = Path.Combine(_testRoot, fileName);
            if (extraMetadataBytes > 0)
            {
                File.WriteAllBytes(target, InsertTextChunk(pngBytes, extraMetadataBytes));
            }
            else
            {
                File.WriteAllBytes(target, pngBytes);
            }

            return target;
        }
        finally
        {
            bitmap.Dispose();
        }
    }

    /// <summary>在 IHDR 之后插入一个 tEXt 数据块：解码忽略它（像素不变），但原文件体积增大。</summary>
    private static byte[] InsertTextChunk(byte[] png, int dataSize)
    {
        const int signatureLen = 8;
        const int lengthLen = 4;
        const int typeLen = 4;
        var chunkTotal = lengthLen + typeLen + dataSize + 4;
        var output = new byte[png.Length + chunkTotal];

        Array.Copy(png, 0, output, 0, signatureLen);
        var ihdrChunkLength = lengthLen + typeLen + BeInt32(png, signatureLen) + 4;
        Array.Copy(png, signatureLen, output, signatureLen, ihdrChunkLength);

        var at = signatureLen + ihdrChunkLength;
        WriteBeInt32(output, at, dataSize);
        at += lengthLen;
        output[at] = (byte)"t"[0];
        output[at + 1] = (byte)"E"[0];
        output[at + 2] = (byte)"X"[0];
        output[at + 3] = (byte)"t"[0];
        at += typeLen;
        var keyword = Encoding.ASCII.GetBytes("Comment");
        Array.Copy(keyword, 0, output, at, keyword.Length);
        var chunkTypeAndDataStart = at - typeLen; // 含 "tEXt" 类型字段，CRC 覆盖 type+data
        at += keyword.Length;
        output[at] = 0;
        at += 1;
        var payload = Encoding.ASCII.GetBytes(new string('z', dataSize - keyword.Length - 1));
        Array.Copy(payload, 0, output, at, payload.Length);
        at += payload.Length;
        // CRC 必须正确，否则生成的 PNG 本身损坏、任何解码器都返回 null。
        var crc = Crc32(output, chunkTypeAndDataStart, typeLen + dataSize);
        WriteBeInt32(output, at, crc);
        at += 4;

        Array.Copy(png, signatureLen + ihdrChunkLength, output, at, png.Length - signatureLen - ihdrChunkLength);
        return output;
    }

    /// <summary>PNG 标准 CRC-32（zlib 多项式 0xEDB88320，初值 0xFFFFFFFF，输出取反）。</summary>
    private static int Crc32(byte[] data, int offset, int length)
    {
        uint crc = 0xFFFFFFFF;
        for (var i = offset; i < offset + length; i++)
        {
            crc ^= data[i];
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return unchecked((int)(crc ^ 0xFFFFFFFF));
    }

    private static int BeInt32(byte[] data, int offset)
    {
        return (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
    }

    private static void WriteBeInt32(byte[] data, int offset, int value)
    {
        data[offset] = (byte)((value >> 24) & 0xFF);
        data[offset + 1] = (byte)((value >> 16) & 0xFF);
        data[offset + 2] = (byte)((value >> 8) & 0xFF);
        data[offset + 3] = (byte)(value & 0xFF);
    }

    private string CreateJpeg(string fileName, int width, int height)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        try
        {
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(SKColors.MediumSeaGreen);
            }

            using var data = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
            var target = Path.Combine(_testRoot, fileName);
            File.WriteAllBytes(target, data.ToArray());
            return target;
        }
        finally
        {
            bitmap.Dispose();
        }
    }

    [Fact]
    public async Task CompressBatchAsync_PngWithRedundantMetadata_WritesSmallerLosslessOutput()
    {
        // 1. Arrange：宽 1px 高 500px 渐变 PNG（带 100KB 元数据冗余），原始约 100KB+。
        var source = CreatePngWithMetadata("big.png", 64, 64, 100_000);
        var service = new ImageCompressService();

        // 2. Act：执行无损压缩。
        var result = await service.CompressBatchAsync([source]);

        // 3. Assert：成功写出到 compressed 子目录，体积减小，且解码像素与原图逐字节一致。
        Assert.True(result.IsSuccess);
        var entry = Assert.Single(result.Data!.Entries);
        Assert.Equal(ImageCompressStatus.Compressed, entry.Status);
        Assert.True(entry.CompressedBytes < entry.OriginalBytes);
        Assert.EndsWith(Path.Combine("compressed", "big.png"), entry.OutputFilePath);
        Assert.True(File.Exists(entry.OutputFilePath));
        Assert.True(new FileInfo(entry.OutputFilePath).Length == entry.CompressedBytes);

        Assert.True(ArePixelsEqual(source, entry.OutputFilePath), "压缩后图片显示像素必须与原图逐字节一致");
    }

    [Fact]
    public async Task CompressBatchAsync_NoGainPng_KeepsOriginalAndWritesNothing()
    {
        // 1. Arrange：无冗余元数据的最优 PNG，重编码体积不会减小。
        var source = CreatePngWithMetadata("tiny.png", 4, 4, 0);
        var service = new ImageCompressService();

        // 2. Act。
        var result = await service.CompressBatchAsync([source]);

        // 3. Assert：判定无收益，不写出任何结果文件。
        Assert.True(result.IsSuccess);
        var entry = Assert.Single(result.Data!.Entries);
        Assert.Equal(ImageCompressStatus.NoGain, entry.Status);
        Assert.Equal(string.Empty, entry.OutputFilePath);
        Assert.False(Directory.Exists(Path.Combine(_testRoot, "compressed"))
                     && Directory.EnumerateFiles(Path.Combine(_testRoot, "compressed")).Any());
    }

    [Fact]
    public async Task CompressBatchAsync_Jpeg_IsSkippedWithoutOutput()
    {
        // 1. Arrange。
        var source = CreateJpeg("photo.jpg", 32, 32);
        var service = new ImageCompressService();

        // 2. Act。
        var result = await service.CompressBatchAsync([source]);

        // 3. Assert：跳过，不产出文件。
        Assert.True(result.IsSuccess);
        var entry = Assert.Single(result.Data!.Entries);
        Assert.Equal(ImageCompressStatus.Skipped, entry.Status);
        Assert.Contains("JPEG", entry.Message);
        Assert.Equal(string.Empty, entry.OutputFilePath);
    }

    [Fact]
    public async Task CompressBatchAsync_SameNameTwice_AppendsSuffixAndKeepsFirst()
    {
        // 1. Arrange。
        var source = CreatePngWithMetadata("dup.png", 48, 48, 60_000);
        var service = new ImageCompressService();
        var outputDirectory = Path.Combine(_testRoot, "compressed");

        // 2. Act：连续两次压缩同一张图。
        var first = await service.CompressBatchAsync([source]);
        var firstPath = first.Data!.Entries[0].OutputFilePath;
        var firstBytes = File.ReadAllBytes(firstPath);

        var second = await service.CompressBatchAsync([source]);
        var secondPath = second.Data!.Entries[0].OutputFilePath;

        // 3. Assert：第二次输出追加 (1)，第一次文件未被覆盖。
        Assert.Equal(Path.Combine(outputDirectory, "dup.png"), firstPath);
        Assert.Equal(Path.Combine(outputDirectory, "dup(1).png"), secondPath);
        Assert.Equal(firstBytes, File.ReadAllBytes(firstPath));
    }

    [Fact]
    public async Task CompressBatchAsync_CorruptFile_FailsInIsolationAndContinues()
    {
        // 1. Arrange：损坏文件在前，正常可压缩 PNG 在后。
        var corrupt = Path.Combine(_testRoot, "broken.png");
        File.WriteAllText(corrupt, "not a real png");
        var good = CreatePngWithMetadata("good.png", 40, 40, 50_000);
        var service = new ImageCompressService();

        // 2. Act。
        var result = await service.CompressBatchAsync([corrupt, good]);

        // 3. Assert：损坏项失败，正常项仍成功，聚合计数一致。
        Assert.True(result.IsSuccess);
        Assert.Collection(result.Data!.Entries,
            e => Assert.Equal(ImageCompressStatus.Failed, e.Status),
            e => Assert.Equal(ImageCompressStatus.Compressed, e.Status));
        Assert.Equal(1, result.Data.FailedCount);
        Assert.Equal(1, result.Data.CompressedCount);
    }

    private static bool ArePixelsEqual(string pathA, string pathB)
    {
        using var a = SKBitmap.Decode(pathA);
        using var b = SKBitmap.Decode(pathB);
        if (a is null || b is null)
        {
            return false;
        }

        if (a.Width != b.Width || a.Height != b.Height)
        {
            return false;
        }

        // 逐像素比较颜色语义（SKColor 与底层存储格式无关，正是无损性要保证的一致性）。
        for (var y = 0; y < a.Height; y++)
        {
            for (var x = 0; x < a.Width; x++)
            {
                if (a.GetPixel(x, y) != b.GetPixel(x, y))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
