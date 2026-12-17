using AzrngTools.Models.Pdf;
using AzrngTools.Services.Pdf;
using NPOI.XWPF.UserModel;
using SkiaSharp;

namespace AzrngTools.Tests.Services.Pdf.MarkdownExport;

/// <summary>
/// Markdown 导出端到端用例：标题/加粗/表格/图片（JPEG 与 PNG）/图片型拒绝（DES-PDF-002）。
/// </summary>
public class PdfMarkdownExportServiceTests
{
    private readonly AsposePdfProcessingService _service = new();

    [Fact]
    public async Task MarkdownExport_Collision_PreservesOriginalDocumentAndUsesPairedImageDirectory()
    {
        var directory = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var source = Path.Combine(directory, "sample.pdf");
            var image = Path.Combine(directory, "source.jpg");
            WordExportFixtureBuilder.CreateJpeg(image);
            WordExportFixtureBuilder.CreateStyledPdf(source, image);
            var target = Path.Combine(directory, "sample.md");
            await File.WriteAllTextAsync(target, "已有内容");
            var result = await _service.ExportMarkdownAsync(new PdfMarkdownExportRequest(source, target, true));
            Assert.True(result.IsSuccess, result.Message);
            Assert.Equal("已有内容", await File.ReadAllTextAsync(target));
            Assert.Equal(Path.Combine(directory, "sample(1).md"), result.Data!.OutputFilePath);
            Assert.Contains("sample(1).assets/img-1.jpg", await File.ReadAllTextAsync(result.Data.OutputFilePath));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    [Fact]
    public async Task MarkdownExport_ShouldRestoreHeadingBoldTableAndImage()
    {
        var tempDirectory = CreateTempDirectory();

        try
        {
            var sourcePdf = Path.Combine(tempDirectory, "styled.pdf");
            var jpegPath = Path.Combine(tempDirectory, "pic.jpg");
            WordExportFixtureBuilder.CreateJpeg(jpegPath);
            WordExportFixtureBuilder.CreateStyledPdf(sourcePdf, jpegPath);
            var outputMd = Path.Combine(tempDirectory, "styled.md");

            var result = await _service.ExportMarkdownAsync(new PdfMarkdownExportRequest(sourcePdf, outputMd, ExportImages: true));

            Assert.True(result.IsSuccess, result.Message);
            Assert.Equal(1, result.Data!.ExportedImageCount);
            Assert.Equal(1, result.Data.HeadingCount);
            Assert.Contains("Markdown 导出完成", result.Message);

            var markdown = await File.ReadAllTextAsync(outputMd);
            // 标题 22pt（正文 11pt 的 2 倍）→ h1；标题词加粗 → run 包裹
            var headingLine = markdown
                .Split('\n')
                .First(line => line.Contains("报告标题"));
            Assert.StartsWith("# ", headingLine.TrimStart());
            Assert.Single(markdown.Split('\n'), line => line.Trim() == "**加粗正文行**");
            Assert.Contains("| 单元格A1 | 单元格B1 |", markdown);
            Assert.Contains("| --- | --- |", markdown);
            Assert.Contains("![图1](styled.assets/img-1.jpg)", markdown);
            Assert.True(File.Exists(Path.Combine(tempDirectory, "styled.assets", "img-1.jpg")));
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MarkdownExport_PdfImage_ShouldPreservePageOrientation(bool flipVertical)
    {
        var tempDirectory = CreateTempDirectory();
        try
        {
            var sourcePdf = Path.Combine(tempDirectory, "flipped.pdf");
            var sourcePng = Path.Combine(tempDirectory, "orientation.png");
            WordExportFixtureBuilder.CreateOrientationPng(sourcePng);
            WordExportFixtureBuilder.CreateVerticallyFlippedImagePdf(sourcePdf, sourcePng, flipVertical);
            var outputMd = Path.Combine(tempDirectory, "flipped.md");

            var result = await _service.ExportMarkdownAsync(new PdfMarkdownExportRequest(sourcePdf, outputMd, ExportImages: true));

            Assert.True(result.IsSuccess, result.Message);
            var imagePath = Path.Combine(tempDirectory, "flipped.assets", "img-1.png");
            Assert.True(File.Exists(imagePath), imagePath);
            using var exportedImage = SKBitmap.Decode(imagePath);
            var topPixel = exportedImage.GetPixel(exportedImage.Width / 2, 5);
            var bottomPixel = exportedImage.GetPixel(exportedImage.Width / 2, exportedImage.Height - 5);
            Assert.Equal(flipVertical ? SKColors.Blue : SKColors.Red, topPixel);
            Assert.Equal(flipVertical ? SKColors.Red : SKColors.Blue, bottomPixel);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [Fact]
    public async Task MarkdownExport_ShouldDecodePngImage()
    {
        var tempDirectory = CreateTempDirectory();

        try
        {
            var sourcePdf = Path.Combine(tempDirectory, "png.pdf");
            var pngPath = Path.Combine(tempDirectory, "pic.png");
            WordExportFixtureBuilder.CreatePng(pngPath);
            WordExportFixtureBuilder.CreateStyledPdf(sourcePdf, pngPath);
            var outputMd = Path.Combine(tempDirectory, "png.md");

            var result = await _service.ExportMarkdownAsync(new PdfMarkdownExportRequest(sourcePdf, outputMd, ExportImages: true));

            Assert.True(result.IsSuccess, result.Message);
            var markdown = await File.ReadAllTextAsync(outputMd);
            Assert.Contains("![图1](png.assets/img-1.png)", markdown);

            var pngBytes = await File.ReadAllBytesAsync(Path.Combine(tempDirectory, "png.assets", "img-1.png"));
            Assert.Equal((byte)0x89, pngBytes[0]);
            Assert.Equal((byte)0x50, pngBytes[1]);
            Assert.Equal((byte)0x4E, pngBytes[2]);
            Assert.Equal((byte)0x47, pngBytes[3]);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [Fact]
    public async Task MarkdownExport_IgnoreImages_ShouldNotCreateAssets()
    {
        var tempDirectory = CreateTempDirectory();

        try
        {
            var sourcePdf = Path.Combine(tempDirectory, "styled.pdf");
            var pngPath = Path.Combine(tempDirectory, "pic.png");
            WordExportFixtureBuilder.CreatePng(pngPath);
            WordExportFixtureBuilder.CreateStyledPdf(sourcePdf, pngPath);
            var outputMd = Path.Combine(tempDirectory, "styled.md");

            var result = await _service.ExportMarkdownAsync(new PdfMarkdownExportRequest(sourcePdf, outputMd, ExportImages: false));

            Assert.True(result.IsSuccess, result.Message);
            Assert.Equal(0, result.Data!.ExportedImageCount);
            Assert.False(Directory.Exists(Path.Combine(tempDirectory, "styled.assets")));

            var markdown = await File.ReadAllTextAsync(outputMd);
            Assert.DoesNotContain("![", markdown);
            Assert.Contains("# **报告标题**", markdown);
            Assert.Contains("| 单元格A1 | 单元格B1 |", markdown);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [Fact]
    public async Task MarkdownExport_PlainText_ShouldNotProduceHeadings()
    {
        var tempDirectory = CreateTempDirectory();

        try
        {
            var sourcePdf = Path.Combine(tempDirectory, "plain.pdf");
            WordExportFixtureBuilder.CreatePlainTextPdf(sourcePdf);
            var outputMd = Path.Combine(tempDirectory, "plain.md");

            var result = await _service.ExportMarkdownAsync(new PdfMarkdownExportRequest(sourcePdf, outputMd, ExportImages: true));

            Assert.True(result.IsSuccess, result.Message);
            Assert.Equal(0, result.Data!.HeadingCount);

            var markdown = await File.ReadAllTextAsync(outputMd);
            Assert.Contains("第一行内容", markdown);
            Assert.DoesNotContain("#", markdown);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 2)]
    public async Task MarkdownExport_MixedPdf_ShouldKeepSparseTextAndOriginalPageNumbers(bool exportImages, int expectedImageCount)
    {
        var tempDirectory = CreateTempDirectory();
        try
        {
            var source = Path.Combine(tempDirectory, "mixed.pdf");
            var image = Path.Combine(tempDirectory, "scan.jpg");
            var output = Path.Combine(tempDirectory, "mixed.md");
            WordExportFixtureBuilder.CreateJpeg(image);
            WordExportFixtureBuilder.CreateMixedPdf(source, image);

            var result = await _service.ExportMarkdownAsync(new(source, output, exportImages));

            Assert.True(result.IsSuccess, result.Message);
            Assert.Equal(new[] { 1, 3 }, result.Data!.PagesWithoutText);
            Assert.Equal(expectedImageCount, result.Data.ExportedImageCount);
            var markdown = await File.ReadAllTextAsync(output);
            Assert.Contains("可提取正文", markdown);
            Assert.Contains("<!-- 第 1 页：无可提取文字 -->", markdown);
            Assert.Contains("<!-- 第 2 页 -->", markdown);
            Assert.Contains("<!-- 第 3 页：无可提取文字 -->", markdown);
            var assetsDirectory = Path.Combine(tempDirectory, "mixed.assets");
            Assert.Equal(exportImages, Directory.Exists(assetsDirectory));
            if (exportImages)
            {
                Assert.Equal(2, Directory.GetFiles(assetsDirectory, "*.jpg").Length);
            }
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [Fact]
    public async Task MarkdownExport_TwoColumnPdf_ShouldKeepReadingOrderAndParagraphsSeparate()
    {
        var tempDirectory = CreateTempDirectory();
        try
        {
            var source = Path.Combine(tempDirectory, "columns.pdf");
            var output = Path.Combine(tempDirectory, "columns.md");
            WordExportFixtureBuilder.CreateTwoColumnPdf(source, includeTable: true);

            var result = await _service.ExportMarkdownAsync(new(source, output, ExportImages: false));

            Assert.True(result.IsSuccess, result.Message);
            var lines = await File.ReadAllLinesAsync(output);
            Assert.Equal(new[]
            {
                "左栏第一行", "左栏第二行", "左栏第三行", "右栏第一行", "右栏第二行", "右栏第三行",
                "| 单元格A1 | 单元格B1 |", "| --- | --- |", "| 单元格A2 | 单元格B2 |"
            }, lines.Where(line => !string.IsNullOrWhiteSpace(line)).ToArray());
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [Fact]
    public async Task MarkdownExport_FilledThinCellBorders_ShouldPreserveTableColumns()
    {
        var tempDirectory = CreateTempDirectory();
        try
        {
            var source = Path.Combine(tempDirectory, "filled-rules.pdf");
            var output = Path.Combine(tempDirectory, "filled-rules.md");
            WordExportFixtureBuilder.CreateRectangleCellTablePdf(source);

            var result = await _service.ExportMarkdownAsync(new(source, output, ExportImages: false));

            Assert.True(result.IsSuccess, result.Message);
            var lines = (await File.ReadAllLinesAsync(output)).Where(line => !string.IsNullOrWhiteSpace(line)).ToArray();
            Assert.Contains("| 接口名称 | 路由 | 鉴权 |", lines);
            Assert.Contains("| 搜索字典 | /api/CodeSystem | 是 |", lines);
            Assert.Contains("| 搜索字典项 | /api/CodeSystem/items/{id} | 是 |", lines);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [Fact]
    public async Task MarkdownExport_UserPdf_ShouldRecoverInterfaceTable()
    {
        var source = @"D:\Downloads\主数据管理接口文档.pdf";
        var outputDirectory = CreateTempDirectory();
        try
        {
            var output = Path.Combine(outputDirectory, "user-sample.md");
            var result = await _service.ExportMarkdownAsync(new(source, output, ExportImages: false));

            Assert.True(result.IsSuccess, result.Message);
            var markdown = await File.ReadAllTextAsync(output);
            Assert.Contains("| 接口名称 | 谓词 | 路由 | 是否需要鉴权 |", markdown);
            Assert.Contains("| 搜索字典 | GET | /api/CodeSystem | 是 |", markdown);
            Assert.Contains("| 提交审核 | POST | /api/Approval/approval | 是 |", markdown);
            Assert.Contains("| 搜索字典项 | GET | /api/CodeSystem/mdm-concept-list/{id} | 是 |", markdown);
            Assert.Contains("| 保存字典项 | PUT | /api/CodeSystem/concept-operation/{id} | 是 |", markdown);
            Assert.Contains("```json", markdown);
            Assert.Contains("\"total\": 1", markdown);
            Assert.Contains("\"useContext\": [{", markdown);
            var firstFence = markdown.IndexOf("```json", StringComparison.Ordinal);
            var secondPageMarker = markdown.IndexOf("<!-- 第 2 页 -->", firstFence, StringComparison.Ordinal);
            Assert.True(firstFence >= 0 && secondPageMarker > firstFence);
            Assert.Contains("```\r\n\r\n<!-- 第 2 页 -->", markdown[firstFence..]);
        }
        finally
        {
            Directory.Delete(outputDirectory, true);
        }
    }

    [Fact]
    public async Task MarkdownExport_UserOAuth2Pdf_ShouldExportUprightDiagrams()
    {
        var source = @"D:\Downloads\统一身份认证OAuth2应用对接文档.pdf";
        var tempDirectory = CreateTempDirectory();
        try
        {
            var output = Path.Combine(tempDirectory, "oauth2.md");
            var result = await _service.ExportMarkdownAsync(new(source, output, ExportImages: true));

            Assert.True(result.IsSuccess, result.Message);
            var assets = Path.Combine(tempDirectory, "oauth2.assets");
            var images = Directory.GetFiles(assets, "*.png");
            Assert.Equal(3, images.Length);
            foreach (var imagePath in images)
            {
                using var image = SKBitmap.Decode(imagePath);
                Assert.True(image.Width > image.Height, $"流程图方向应为横向，实际 {image.Width}x{image.Height}");
            }
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [Fact]
    public async Task MarkdownExport_ImageOnlyPdf_ShouldFailWithoutOutputFile()
    {
        var tempDirectory = CreateTempDirectory();

        try
        {
            var sourcePdf = Path.Combine(tempDirectory, "scan.pdf");
            var pngPath = Path.Combine(tempDirectory, "pic.png");
            WordExportFixtureBuilder.CreatePng(pngPath);
            WordExportFixtureBuilder.CreateImageOnlyPdf(sourcePdf, pngPath);
            var outputMd = Path.Combine(tempDirectory, "scan.md");

            var result = await _service.ExportMarkdownAsync(new PdfMarkdownExportRequest(sourcePdf, outputMd, ExportImages: true));

            Assert.False(result.IsSuccess);
            Assert.Contains("无可提取文本", result.Message);
            Assert.False(File.Exists(outputMd));
            Assert.False(Directory.Exists(Path.Combine(tempDirectory, "scan.assets")));
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [Fact]
    public async Task MarkdownExport_NonMarkdownOutputPath_ShouldFailValidation()
    {
        var tempDirectory = CreateTempDirectory();

        try
        {
            var sourcePdf = Path.Combine(tempDirectory, "plain.pdf");
            WordExportFixtureBuilder.CreatePlainTextPdf(sourcePdf);
            var outputTxt = Path.Combine(tempDirectory, "plain.txt");

            var result = await _service.ExportMarkdownAsync(new PdfMarkdownExportRequest(sourcePdf, outputTxt, ExportImages: true));

            Assert.False(result.IsSuccess);
            Assert.Contains(".md", result.Message);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    [Fact]
    public async Task WordExport_ShouldEmbedPngImageAfterFormatExtension()
    {
        var tempDirectory = CreateTempDirectory();

        try
        {
            var sourcePdf = Path.Combine(tempDirectory, "png.pdf");
            var pngPath = Path.Combine(tempDirectory, "pic.png");
            WordExportFixtureBuilder.CreatePng(pngPath);
            WordExportFixtureBuilder.CreateStyledPdf(sourcePdf, pngPath);
            var outputDocx = Path.Combine(tempDirectory, "png.docx");

            var result = await _service.ExportWordAsync(new PdfWordExportRequest(sourcePdf, outputDocx));

            Assert.True(result.IsSuccess, result.Message);
            using var document = new XWPFDocument(File.OpenRead(outputDocx));
            var picture = Assert.Single(document.AllPictures);
            Assert.True(picture.FileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase), picture.FileName);
        }
        finally
        {
            Directory.Delete(tempDirectory, true);
        }
    }

    private static string CreateTempDirectory()
    {
        var tempDirectory = Path.Combine(Path.GetTempPath(), "AzrngToolsMarkdownExportTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        return tempDirectory;
    }
}
