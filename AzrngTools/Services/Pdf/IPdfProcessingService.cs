using Azrng.Core.Results;
using AzrngTools.Models.Pdf;

namespace AzrngTools.Services.Pdf;

public interface IPdfProcessingService
{
    string LicenseStatusText { get; }

    bool IsEvaluationMode { get; }

    Task<IResultModel<PdfLoadedFileSummary>> LoadMetadataAsync(string filePath, CancellationToken cancellationToken = default);

    Task<IResultModel<PdfSplitResult>> SplitAsync(PdfSplitRequest request, CancellationToken cancellationToken = default);

    Task<IResultModel<PdfWordExportResult>> ExportWordAsync(PdfWordExportRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// 转换含可提取文字的 PDF。配图可选，混合文档返回无文字页码，整份无文字的扫描件返回失败。
    /// </summary>
    Task<IResultModel<PdfMarkdownExportResult>> ExportMarkdownAsync(PdfMarkdownExportRequest request, CancellationToken cancellationToken = default);
}
