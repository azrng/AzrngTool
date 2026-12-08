namespace AzrngTools.Models.Image;

/// <summary>
/// 批量图片无损压缩结果。
/// </summary>
/// <param name="Entries">逐张处理结果，顺序与输入一致。</param>
/// <param name="CompressedCount">实际写出且体积减小的张数。</param>
/// <param name="SkippedCount">因格式不支持无损而跳过的张数。</param>
/// <param name="FailedCount">失败张数。</param>
/// <param name="SavedBytes">合计节省字节数（仅统计实际写出且减小的项）。</param>
public sealed record ImageCompressBatchResult(
    IReadOnlyList<ImageCompressEntry> Entries,
    int CompressedCount,
    int SkippedCount,
    int FailedCount,
    long SavedBytes);
