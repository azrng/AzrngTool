using PdfSharp.Drawing;
using PdfSharp.Fonts;
using SkiaSharp;

namespace AzrngTools.Tests.Services.Pdf;

/// <summary>
/// 测试专用字体解析器：PdfSharp 在 .NET 下无内置系统字体解析，
/// 统一映射到系统自带的等线单文件字体（含中文字形）。
/// </summary>
internal sealed class TestFontResolver : IFontResolver
{
    public static readonly TestFontResolver Instance = new();

    private const string RegularFace = "Deng-Regular";
    private const string BoldFace = "Deng-Bold";

    private TestFontResolver()
    {
    }

    public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
    {
        return new FontResolverInfo(isBold ? BoldFace : RegularFace);
    }

    public byte[] GetFont(string faceName)
    {
        return faceName == BoldFace
            ? File.ReadAllBytes(@"C:\Windows\Fonts\Dengb.ttf")
            : File.ReadAllBytes(@"C:\Windows\Fonts\Deng.ttf");
    }
}

/// <summary>
/// Word 导出还原度测试的 PDF 样张构造器：字号 / 加粗 / 有线表格 / JPEG 图片。
/// </summary>
internal static class WordExportFixtureBuilder
{
    static WordExportFixtureBuilder()
    {
        // PdfSharp 6.5.0 起 MIT 变更为 AGPL-3.0，构造 PdfDocument 前必须显式接受 license
        //（义务口径见 AzrngTools.csproj 中的版本注释）；不设置时全部 PdfSharp fixture 用例抛 PdfSharpLicenseException
        PdfSharp.PdfSharpLicense.SetAgplLicense();
        GlobalFontSettings.FontResolver = TestFontResolver.Instance;
    }

    /// <summary>
    /// 生成含大字号加粗标题、普通正文、加粗正文、2×2 有线表格与 JPEG 图片的单页 PDF。
    /// </summary>
    public static void CreateStyledPdf(string path, string jpegPath)
    {
        var document = new PdfSharp.Pdf.PdfDocument();
        var page = document.AddPage();
        using var graphics = XGraphics.FromPdfPage(page);

        graphics.DrawString("报告标题", new XFont("DengXian", 22, XFontStyleEx.Bold), XBrushes.Black, 40, 60);
        graphics.DrawString("正文第一行", new XFont("DengXian", 11), XBrushes.Black, 40, 100);
        graphics.DrawString("加粗正文行", new XFont("DengXian", 11, XFontStyleEx.Bold), XBrushes.Black, 40, 120);

        DrawTable(graphics, top: 160);

        using var image = XImage.FromFile(jpegPath);
        graphics.DrawImage(image, 320, 40, 80, 60);

        document.Save(path);
    }

    /// <summary>
    /// 生成仅含三行文本的单页 PDF（无表格线与图片），用于纯文本回归基线。
    /// </summary>
    public static void CreatePlainTextPdf(string path)
    {
        var document = new PdfSharp.Pdf.PdfDocument();
        var page = document.AddPage();
        using var graphics = XGraphics.FromPdfPage(page);

        graphics.DrawString("第一行内容", new XFont("DengXian", 12), XBrushes.Black, 40, 80);
        graphics.DrawString("第二行内容", new XFont("DengXian", 12), XBrushes.Black, 40, 110);
        graphics.DrawString("第三行内容", new XFont("DengXian", 12), XBrushes.Black, 40, 140);

        document.Save(path);
    }

    /// <summary>
    /// 生成双栏单页 PDF：左右两栏各三行且基线对齐，用于验证阅读顺序不被跨栏串行破坏。
    /// </summary>
    public static void CreateTwoColumnPdf(string path, bool includeTable = false)
    {
        var document = new PdfSharp.Pdf.PdfDocument();
        var page = document.AddPage();
        using var graphics = XGraphics.FromPdfPage(page);

        var font = new XFont("DengXian", 12);
        graphics.DrawString("左栏第一行", font, XBrushes.Black, 40, 80);
        graphics.DrawString("左栏第二行", font, XBrushes.Black, 40, 110);
        graphics.DrawString("左栏第三行", font, XBrushes.Black, 40, 140);
        graphics.DrawString("右栏第一行", font, XBrushes.Black, 320, 80);
        graphics.DrawString("右栏第二行", font, XBrushes.Black, 320, 110);
        graphics.DrawString("右栏第三行", font, XBrushes.Black, 320, 140);

        if (includeTable)
        {
            DrawTable(graphics, top: 185);
        }
        document.Save(path);
    }

    /// <summary>
    /// 生成以单元格矩形路径绘制边框的无标题表格，用于覆盖常见 PDF 表格线编码形态。
    /// </summary>
    public static void CreateRectangleCellTablePdf(string path)
    {
        var document = new PdfSharp.Pdf.PdfDocument();
        var page = document.AddPage();
        using var graphics = XGraphics.FromPdfPage(page);

        var left = 40d;
        var top = 100d;
        var columnWidths = new[] { 100d, 180d, 100d };
        var rowHeight = 35d;
        for (var row = 0; row < 3; row++)
        {
            var x = left;
            for (var column = 0; column < columnWidths.Length; column++)
            {
                var cellTop = top + row * rowHeight;
                const double ruleThickness = 0.75;
                graphics.DrawRectangle(XBrushes.LightGray, x, cellTop, columnWidths[column], ruleThickness);
                graphics.DrawRectangle(XBrushes.LightGray, x, cellTop + rowHeight - ruleThickness, columnWidths[column], ruleThickness);
                graphics.DrawRectangle(XBrushes.LightGray, x, cellTop, ruleThickness, rowHeight);
                graphics.DrawRectangle(XBrushes.LightGray, x + columnWidths[column] - ruleThickness, cellTop, ruleThickness, rowHeight);
                var text = row == 0
                    ? new[] { "接口名称", "路由", "鉴权" }[column]
                    : row == 1
                        ? new[] { "搜索字典", "/api/CodeSystem", "是" }[column]
                        : new[] { "搜索字典项", "/api/CodeSystem/items/{id}", "是" }[column];
                graphics.DrawString(text, new XFont("DengXian", 10), XBrushes.Black, x + 6, top + row * rowHeight + 22);
                x += columnWidths[column];
            }
        }

        document.Save(path);
    }

    private static void DrawTable(XGraphics graphics, double top)
    {
        var pen = XPens.Black;
        graphics.DrawLine(pen, 40, top, 300, top);
        graphics.DrawLine(pen, 40, top + 40, 300, top + 40);
        graphics.DrawLine(pen, 40, top + 80, 300, top + 80);
        graphics.DrawLine(pen, 40, top, 40, top + 80);
        graphics.DrawLine(pen, 170, top, 170, top + 80);
        graphics.DrawLine(pen, 300, top, 300, top + 80);
        var font = new XFont("DengXian", 11);
        graphics.DrawString("单元格A1", font, XBrushes.Black, 50, top + 25);
        graphics.DrawString("单元格B1", font, XBrushes.Black, 180, top + 25);
        graphics.DrawString("单元格A2", font, XBrushes.Black, 50, top + 65);
        graphics.DrawString("单元格B2", font, XBrushes.Black, 180, top + 65);
    }

    public static void CreateOrientationPng(string path)
    {
        using var bitmap = new SKBitmap(40, 80);
        for (var y = 0; y < bitmap.Height; y++)
        {
            var color = y < bitmap.Height / 2 ? SKColors.Red : SKColors.Blue;
            for (var x = 0; x < bitmap.Width; x++)
            {
                bitmap.SetPixel(x, y, color);
            }
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = File.Create(path);
        data.SaveTo(stream);
    }

    public static void CreateJpeg(string path)
    {
        using var bitmap = new SKBitmap(64, 64);
        bitmap.Erase(SKColors.SteelBlue);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        using var stream = File.OpenWrite(path);
        data.SaveTo(stream);
    }

    /// <summary>
    /// 生成不透明 PNG 图片（经 PDF 嵌入后为非 JPEG 滤镜，验证 TryGetPng 解码路径）。
    /// </summary>
    public static void CreatePng(string path)
    {
        using var bitmap = new SKBitmap(48, 48);
        bitmap.Erase(SKColors.IndianRed);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = File.OpenWrite(path);
        data.SaveTo(stream);
    }

    /// <summary>
    /// 生成仅含一张图片、无任何文本的单页 PDF（图片型/扫描件判定用例）。
    /// </summary>
    public static void CreateImageOnlyPdf(string path, string imagePath)
    {
        var document = new PdfSharp.Pdf.PdfDocument();
        var page = document.AddPage();
        using var graphics = XGraphics.FromPdfPage(page);
        using var image = XImage.FromFile(imagePath);
        graphics.DrawImage(image, 40, 40, 300, 300);
        document.Save(path);
    }

    /// <summary>
    /// 生成使用负垂直缩放矩阵绘制图片的 PDF，模拟图片在 PDF 中翻转的情况。
    /// </summary>
    public static void CreateVerticallyFlippedImagePdf(string path, string imagePath, bool flipVertical = true)
    {
        using var document = new PdfSharp.Pdf.PdfDocument();
        var page = document.AddPage();
        using var graphics = XGraphics.FromPdfPage(page);
        using var image = XImage.FromFile(imagePath);
        graphics.DrawString("图片方向测试", new XFont("DengXian", 12), XBrushes.Black, 40, 30);
        var state = graphics.Save();
        if (flipVertical)
        {
            graphics.TranslateTransform(0, 400);
            graphics.ScaleTransform(1, -1);
        }
        graphics.DrawImage(image, 40, 40, 300, 180);
        graphics.Restore(state);
        document.Save(path);
    }

    public static void CreateMixedPdf(string path, string imagePath)
    {
        using var document = new PdfSharp.Pdf.PdfDocument();
        using var image = XImage.FromFile(imagePath);
        using (var graphics = XGraphics.FromPdfPage(document.AddPage()))
        {
            graphics.DrawImage(image, 40, 40, 300, 300);
        }
        using (var graphics = XGraphics.FromPdfPage(document.AddPage()))
        {
            graphics.DrawString("可提取正文", new XFont("DengXian", 12), XBrushes.Black, 40, 80);
        }
        using (var graphics = XGraphics.FromPdfPage(document.AddPage()))
        {
            graphics.DrawImage(image, 40, 40, 300, 300);
        }
        document.Save(path);
    }
}
