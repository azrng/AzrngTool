using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AzrngTools.Tests.Views;

// 测试用 App：继承真实 App 复用资源图与 DI 装配，跳过启动更新检查
// （测试进程入口程序集是 testhost，RegisterBusinessServices 扫描不到 IAppUpdateCoordinatorService）
internal sealed class CaptureApp : AzrngTools.App
{
    public override void OnFrameworkInitializationCompleted()
    {
        Program.RegisterUiThreadExceptionHandler();
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = Services.GetRequiredService<global::AzrngTools.Views.MainWindow>();
        }
    }

    // 持久化服务替换为临时目录实例：真实服务指向 %LOCALAPPDATA%\AzrngTools，
    // window.Show() 触发会话恢复会读取用户存档，恢复后的属性变动还会回写，
    // 测试必须隔离以免结果随开发机数据漂移并污染用户配置
    protected override void ConfigureServices(ServiceCollection services)
    {
        base.ConfigureServices(services);

        var storageRoot = Path.Combine(Path.GetTempPath(), "AzrngTools.Tests",
            "main-window-header-" + Guid.NewGuid().ToString("N"));
        services.AddSingleton<AzrngTools.Services.IThemePreferenceService>(
            new AzrngTools.Services.ThemePreferenceService(storageRoot));
        services.AddSingleton<AzrngTools.Services.IPageInputStoreService>(
            new AzrngTools.Services.PageInputStoreService(storageRoot));
        services.AddSingleton<AzrngTools.Services.IToolUsageStatsService>(
            new AzrngTools.Services.ToolUsageStatsService(Path.Combine(storageRoot, "tool-usage-stats.json")));
    }
}

// 纯色应用壳与真实工具页共用明暗两套资源。
[Collection("AvaloniaHeadlessRegression")]
public class MainWindowHeaderRestoreTests
{
    [Theory]
    [InlineData(1280)]
    [InlineData(1440)]
    [InlineData(1920)]
    public async Task Header_SolidBarAlignsWithNativeDecorationsAndThemeSwitch(int width)
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(CaptureApp));
        await session.Dispatch(() =>
        {
            var app = Assert.IsType<CaptureApp>(Application.Current);
            var window = app.Services.GetRequiredService<global::AzrngTools.Views.MainWindow>();
            window.Width = width;
            window.Show();

            var rootGrid = Assert.IsType<Grid>(window.Content);
            var strip = Assert.IsType<Border>(rootGrid.Children[0]);
            Assert.Equal(44, strip.Bounds.Height);
            Assert.IsAssignableFrom<Avalonia.Media.ISolidColorBrush>(strip.Background);

            var titleBar = Assert.Single(window.GetVisualDescendants().OfType<Ursa.Controls.TitleBar>());
            Assert.Equal(strip.Bounds.Height, titleBar.Bounds.Height);
            var title = Assert.Single(titleBar.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "AzrngTools");
            var brand = Assert.Single(titleBar.GetVisualDescendants().OfType<Border>(), border => border.Classes.Contains("shell-brand"));
            Assert.DoesNotContain(titleBar.GetVisualDescendants().OfType<Button>(), button => button.Name == "TitleSearchButton");
            var motto = Assert.Single(titleBar.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text == "放下个人素质，享受缺德人生");
            var toggle = Assert.Single(titleBar.GetVisualDescendants().OfType<Ursa.Controls.ThemeToggleButton>());
            Point Center(Control control) =>
                control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

            foreach (var control in new Control[] { brand, title, motto, toggle })
            {
                Assert.InRange(Center(control).Y, 21, 23);
            }

            Assert.True(Center(brand).X < Center(title).X);
            Assert.True(Center(motto).X - motto.Bounds.Width / 2 > window.Bounds.Width / 2);
            Assert.True(Center(motto).X + motto.Bounds.Width / 2 < Center(toggle).X - toggle.Bounds.Width / 2);

            Assert.True(app.Resources.TryGetResource(
                Ursa.Controls.UrsaWindow.KEY_URSAWINDOW_DRAWN_DECORATIONS, null, out var themeResource));
            var decorationsTheme = Assert.IsType<Avalonia.Styling.ControlTheme>(themeResource);
            var heightSetter = Assert.Single(decorationsTheme.Setters.OfType<Avalonia.Styling.Setter>(),
                setter => setter.Property == Avalonia.Controls.Chrome.WindowDrawnDecorations.DefaultTitleBarHeightProperty);
            Assert.Equal(44d, heightSetter.Value);

            // 原生装饰只在实机完整显示，树中存在关闭按钮时核对右侧间距。
            var closeButton = window.GetLogicalDescendants().OfType<Button>()
                .FirstOrDefault(button => button.Name == "PART_CloseButton");
            if (closeButton is not null)
            {
                var closeRight = closeButton.TranslatePoint(new Point(closeButton.Bounds.Width, 0), window)!.Value.X;
                Assert.True(window.Width - closeRight >= 8);
            }
            window.Close();
        }, CancellationToken.None);
    }
}
