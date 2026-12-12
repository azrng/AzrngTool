namespace AzrngTools.Models.Word;

/// <summary>
/// Word 转 Markdown 转换请求：源 docx 路径、输出 md 路径与图片导出开关。
/// </summary>
/// <param name="SourceFilePath">源 .docx 文件路径。</param>
/// <param name="OutputFilePath">输出 .md 文件路径。</param>
/// <param name="ExportImages">是否导出图片到 &lt;md 文件名&gt;.assets 目录并使用相对引用；false 时忽略全部图片。</param>
/// <param name="OverwriteExisting">用户在保存对话框确认覆盖当前目标时为真。</param>
public sealed record WordMarkdownConvertRequest(
    string SourceFilePath,
    string OutputFilePath,
    bool ExportImages,
    bool OverwriteExisting = false);
