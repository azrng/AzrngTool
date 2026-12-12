using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AzrngTools.Services;
using AzrngTools.ViewModels;
using AzrngTools.Views;
using Microsoft.Extensions.DependencyInjection;

namespace AzrngTools.Tests.Views;

[Collection("AvaloniaHeadlessRegression")]
public class MainWindowSearchTests
{
    [Fact]
    public async Task Usage_OnlyCountsManualToolChanges_AndRefreshesThreeCardsOnHome()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(CaptureApp));
        await session.Dispatch(() =>
        {
            var services = App.Current.Services;
            var stats = services.GetRequiredService<IToolUsageStatsService>();
            var store = Assert.IsType<PageInputStoreService>(services.GetRequiredService<IPageInputStoreService>());
            var window = new MainWindow();
            var vm = Assert.IsType<MainWindowViewModel>(window.DataContext);
            var mime = vm.GroupMenuItems.SelectMany(group => group.Child).Single(menu => menu.Title == "MIME类型查询");
            store.Save("main-window", new Dictionary<string, string?> { ["SelectedListItem"] = mime.MenuType!.FullName });
            store.FlushPendingPagesForTests();
            window.Show();
            Assert.Same(mime, vm.SelectedListItem);
            Assert.Empty(stats.GetTopToolKeys(3));
            vm.SelectMenuCommand.Execute(mime);
            Assert.Empty(stats.GetTopToolKeys(3));

            vm.SearchKeyword = "PDF";
            Assert.True(vm.OpenSearchCandidate());
            vm.GoHomeCommand.Execute(null);
            Assert.Equal("PDF管理", vm.RootMenuItems[0].Title);
            Assert.Equal("文档工具", vm.RootMenuItems[0].ToolTip);
            vm.SelectMenuCommand.Execute(vm.RootMenuItems[0]);
            vm.SelectMenuCommand.Execute(mime);
            vm.GoHomeCommand.Execute(null);
            Assert.Equal(new[] { "PDF管理", "MIME类型查询", "JSON格式化" }, vm.RootMenuItems.Select(m => m.Title));
            Assert.Equal(2, stats.GetTopToolKeys(10).Count);
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task CollapsedSidebar_ClickGroup_ExpandsOnlyThatGroupWithoutChangingPage()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(CaptureApp));
        await session.Dispatch(() =>
        {
            var window = new MainWindow();
            window.Show();
            var vm = Assert.IsType<MainWindowViewModel>(window.DataContext);
            var page = vm.CurrentPage;
            vm.GroupMenuItems[0].IsExpanded = true;
            vm.SearchKeyword = "PDF";
            vm.IsSidebarCollapsed = true;
            window.UpdateLayout();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();

            var icons = window.GetVisualDescendants().OfType<Button>()
                .Where(b => b.IsEffectivelyVisible && b.Classes.Contains("shell-group-icon")).ToArray();
            Assert.Equal(vm.GroupMenuItems.Select(g => g.Title), icons.Select(AutomationProperties.GetName));
            var icon = icons.Last();
            Assert.Equal(vm.GroupMenuItems.Last().Title, ToolTip.GetTip(icon));
            var point = icon.TranslatePoint(new Point(icon.Bounds.Width / 2, icon.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.False(vm.IsSidebarCollapsed);
            Assert.Equal(string.Empty, vm.SearchKeyword);
            Assert.Same(vm.GroupMenuItems.Last(), Assert.Single(vm.GroupMenuItems, group => group.IsExpanded));
            Assert.Same(page, vm.CurrentPage);
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Filter_CancelAndConfirm_UseSeparateCandidateAndRestoreEditingFocus()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(CaptureApp));
        await session.Dispatch(() =>
        {
            var window = new MainWindow();
            window.Show();
            var vm = Assert.IsType<MainWindowViewModel>(window.DataContext);
            var tool = vm.GroupMenuItems.SelectMany(group => group.Child!).Single(menu => menu.Title == "MIME类型查询");
            vm.SelectMenuCommand.Execute(tool);
            window.UpdateLayout();
            var search = window.FindControl<TextBox>("SidebarSearchBox")!;
            var editor = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.PlaceholderText?.Contains("MIME") == true);
            editor.Text = "application/json";
            vm.IsSidebarCollapsed = true;
            Assert.True(editor.Focus());
            void Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
                => window.FocusManager!.GetFocusedElement()!.RaiseEvent(new KeyEventArgs
                {
                    RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers
                });

            Press(Key.K, KeyModifiers.Control);
            Assert.True(vm.IsSidebarCollapsed);
            Assert.True(editor.IsFocused);
            vm.IsSidebarCollapsed = false;
            window.UpdateLayout();
            Assert.True(search.Focus());
            search.Text = "JSON";
            Press(Key.Down);
            Assert.Equal(1, vm.CandidateIndex);
            Assert.Equal(vm.TotalToolCount, vm.GroupMenuItems.Sum(group => group.Child.Count));
            Assert.Equal(tool.MenuType, vm.SelectedListItem!.MenuType);
            Press(Key.Escape);
            Assert.True(editor.IsFocused);
            Assert.Equal("application/json", editor.Text);
            Assert.Equal(string.Empty, vm.SearchKeyword);

            Assert.True(search.Focus());
            search.Text = "PDF";
            // 快速确认要使用刚输入的关键词，不能打开尚未完成防抖的旧候选。
            Press(Key.Enter);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("PDF管理", vm.SelectedListItem!.Title);
            Assert.Equal(string.Empty, vm.SearchKeyword);

            Assert.True(search.Focus());
            search.Text = "没有这个工具";
            Press(Key.Enter);
            Assert.Empty(vm.SearchResults);
            Assert.Equal("PDF管理", vm.SelectedListItem!.Title);
            search.Text = "文档工具";
            Press(Key.Down);
            window.UpdateLayout();
            var list = window.FindControl<ListBox>("SearchResultsList")!;
            var item = Assert.IsType<ListBoxItem>(list.ContainerFromIndex(1));
            var point = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Word转Markdown", vm.SelectedListItem!.Title);
            Assert.Equal(string.Empty, vm.SearchKeyword);
            Assert.True(vm.SelectedListItem!.IsCurrent);
            Assert.True(vm.GroupMenuItems.Single(group => group.Title == "文档工具").IsExpanded);
            window.Close();
        }, CancellationToken.None);
    }
}
