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

            var titleSearch = Assert.Single(window.GetVisualDescendants().OfType<Button>(),
                button => button.Name == "TitleSearchButton");
            var sidebarSearch = window.FindControl<TextBox>("SidebarSearchBox")!;
            void ClickTitleSearch()
            {
                var center = new Point(titleSearch.Bounds.Width / 2, titleSearch.Bounds.Height / 2);
                var point = titleSearch.TranslatePoint(center, window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
            }

            vm.IsSidebarCollapsed = true;
            ClickTitleSearch();
            Assert.True(sidebarSearch.IsFocused);

            var json = Assert.Single(home.GetVisualDescendants().OfType<Button>(),
                button => button.Classes.Contains("shell-quick") && button.CommandParameter is MenuBar { Title: "JSON格式化" });
            Assert.True(json.Command!.CanExecute(json.CommandParameter));
            json.Command.Execute(json.CommandParameter);
            Dispatcher.UIThread.RunJobs();
            var editor = Assert.Single(pageHost.GetVisualDescendants().OfType<TextEditor>());
            editor.Text = "{\"status\": true}";
            Assert.Equal(Color.Parse("#2753A8"), HighlightColor(editor, "FieldName"));

            Assert.True(editor.TextArea.Focus());
            ClickTitleSearch();
            Assert.True(sidebarSearch.IsFocused);
            sidebarSearch.Text = "PDF";
            ClickTitleSearch();
            sidebarSearch.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            Assert.True(editor.TextArea.IsFocused);
            Assert.Equal("", sidebarSearch.Text);
            Assert.Equal("{\"status\": true}", editor.Text);

            Assert.True(titleSearch.Focus(NavigationMethod.Tab));
            titleSearch.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            Assert.True(sidebarSearch.IsFocused);
            sidebarSearch.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            Assert.True(titleSearch.IsFocused);

            app.RequestedThemeVariant = ThemeVariant.Dark;
            Dispatcher.UIThread.RunJobs();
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
