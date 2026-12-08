namespace AzrngTools.Models.Image;

/// <summary>
/// 压缩结果展示行（含预格式化文本与状态徽标，供界面直接绑定）。
/// </summary>
/// <param name="FileName">文件名。</param>
/// <param name="StatusText">状态文案（已压缩 / 无收益 / 已跳过 / 失败）。</param>
/// <param name="DetailText">明细文案（压缩前后大小、节省或原因、输出路径）。</param>
/// <param name="Status">处理状态枚举，供徽标配色。</param>
public sealed record ImageCompressRow(
    string FileName,
    string StatusText,
    string DetailText,
    ImageCompressStatus Status);
