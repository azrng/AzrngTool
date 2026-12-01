namespace AzrngTools.Models.Image;

/// <summary>
/// 单张图片的压缩结果条目，供页面逐行展示。
/// </summary>
/// <param name="SourceFilePath">源图片绝对路径。</param>
/// <param name="FileName">源文件名（含扩展名）。</param>
/// <param name="OutputFilePath">输出文件绝对路径；未写出（NoGain/Skipped/Failed）时为空字符串。</param>
/// <param name="Status">处理状态。</param>
/// <param name="OriginalBytes">原始文件字节数。</param>
/// <param name="CompressedBytes">压缩后字节数；未写出时等于 OriginalBytes。</param>
/// <param name="Message">状态说明文字。</param>
public sealed record ImageCompressEntry(
    string SourceFilePath,
    string FileName,
    string OutputFilePath,
    ImageCompressStatus Status,
    long OriginalBytes,
    long CompressedBytes,
    string Message);
