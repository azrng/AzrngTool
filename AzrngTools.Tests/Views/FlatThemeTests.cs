using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AzrngTools.Models;
using AzrngTools.ViewModels;
using AzrngTools.Views;

namespace AzrngTools.Tests.Views;

[Collection("AvaloniaHeadlessRegression")]
public class FlatThemeTests
{
    [Fact]
    public async Task LauncherAndTools_UseConfirmedFlatThemeAndKeepRealNavigation()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(CaptureApp));
        await session.Dispatch(() =>
        {
            var app = Assert.IsType<CaptureApp>(Application.Current);
            app.RequestedThemeVariant = ThemeVariant.Light;
            var window = new MainWindow();
            window.Show();
            var vm = Assert.IsType<MainWindowViewModel>(window.DataContext);
            var pageHost = window.FindControl<ContentControl>("PageHost")!;
            var home = Assert.Single(pageHost.GetVisualDescendants().OfType<OverviewPageView>());
            Assert.Equal(new[] { 3, 3, 2 }, vm.HomeGroupRows.Select(row => row.Groups.Count));
            Assert.Equal(vm.TotalToolCount, home.GetVisualDescendants().OfType<Button>()
                .Count(button => button.Classes.Contains("shell-tool-row")));
            Assert.DoesNotContain(home.GetVisualDescendants().OfType<Border>(),
                border => border.Background is LinearGradientBrush);

            var sidebarSearch = window.FindControl<TextBox>("SidebarSearchBox")!;
            Assert.True(sidebarSearch.IsEffectivelyVisible);
            var motto = Assert.Single(window.GetVisualDescendants().OfType<Ursa.Controls.TitleBar>())
                .GetVisualDescendants().OfType<TextBlock>().Single(text => text.Classes.Contains("badge-text"));
            var lightColor = Assert.IsAssignableFrom<ISolidColorBrush>(motto.Foreground).Color;

            var json = Assert.Single(home.GetVisualDescendants().OfType<Button>(),
                button => button.Classes.Contains("shell-quick") && button.CommandParameter is MenuBar { Title: "JSON格式化" });
            Assert.True(json.Command!.CanExecute(json.CommandParameter));
            json.Command.Execute(json.CommandParameter);
            Dispatcher.UIThread.RunJobs();
            var editor = Assert.Single(pageHost.GetVisualDescendants().OfType<TextEditor>());
            editor.Text = "{\"status\": true}";
            Assert.Equal(Color.Parse("#2753A8"), HighlightColor(editor, "FieldName"));

            Assert.True(editor.TextArea.Focus());
            var center = new Point(sidebarSearch.Bounds.Width / 2, sidebarSearch.Bounds.Height / 2);
            var point = sidebarSearch.TranslatePoint(center, window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Assert.True(sidebarSearch.IsFocused);
            sidebarSearch.Text = "PDF";
            sidebarSearch.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            Assert.True(editor.TextArea.IsFocused);
            Assert.Equal("", sidebarSearch.Text);
            Assert.Equal("{\"status\": true}", editor.Text);

            app.RequestedThemeVariant = ThemeVariant.Dark;
            Dispatcher.UIThread.RunJobs();
            Assert.NotEqual(lightColor, Assert.IsAssignableFrom<ISolidColorBrush>(motto.Foreground).Color);
            Assert.Equal(Color.Parse("#9AB9FC"), HighlightColor(editor, "FieldName"));
            Assert.Equal(Color.Parse("#EDF2FA"), HighlightColor(editor, "Punctuation"));
            Assert.Equal("{\"status\": true}", editor.Text);

            var pdf = vm.GroupMenuItems.SelectMany(group => group.Child).Single(tool => tool.Title == "PDF管理");
            vm.SelectMenuCommand.Execute(pdf);
            Dispatcher.UIThread.RunJobs();
            var filePickerTitle = Assert.Single(pageHost.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "选择 PDF");
            var presenter = filePickerTitle.FindAncestorOfType<ContentPresenter>()!;
            Assert.Equal(Color.Parse("#94BDFF"), Assert.IsAssignableFrom<ISolidColorBrush>(presenter.Background).Color);
            Assert.Equal(Color.Parse("#0B1728"), Assert.IsAssignableFrom<ISolidColorBrush>(filePickerTitle.Foreground).Color);
            window.Close();
        }, CancellationToken.None);
    }

    private static Color HighlightColor(TextEditor editor, string name) =>
        Assert.IsAssignableFrom<ISolidColorBrush>(editor.SyntaxHighlighting!.GetNamedColor(name)!.Foreground!.GetBrush(null)).Color;
}
