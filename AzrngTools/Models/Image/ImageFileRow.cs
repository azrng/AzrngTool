namespace AzrngTools.Models.Image;

/// <summary>
/// 图片清单展示行（含预格式化大小文本，供界面直接绑定，免转换器）。
/// </summary>
/// <param name="FilePath">图片绝对路径。</param>
/// <param name="FileName">文件名。</param>
/// <param name="SizeText">格式化后的文件大小文本。</param>
public sealed record ImageFileRow(
    string FilePath,
    string FileName,
    string SizeText);
