using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AzrngTools.ViewModels;
using AzrngTools.Views;

namespace AzrngTools.Tests.Views;

[Collection("AvaloniaHeadlessRegression")]
public class MainWindowSearchTests
{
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
            Assert.Equal("PDF管理", vm.CurrentPageTitle);
            Assert.Empty(vm.SearchKeyword);

            Assert.True(search.Focus());
            search.Text = "没有这个工具";
            Press(Key.Enter);
            Assert.Empty(vm.SearchResults);
            Assert.Equal("PDF管理", vm.CurrentPageTitle);
            search.Text = "文档工具";
            Press(Key.Down);
            window.UpdateLayout();
            var list = window.FindControl<ListBox>("SearchResultsList")!;
            var item = Assert.IsType<ListBoxItem>(list.ContainerFromIndex(1));
            var point = item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Word转Markdown", vm.CurrentPageTitle);
            Assert.Empty(vm.SearchKeyword);
            Assert.True(vm.SelectedListItem!.IsCurrent);
            Assert.True(vm.GroupMenuItems.Single(group => group.Title == "文档工具").IsExpanded);
            window.Close();
        }, CancellationToken.None);
    }
}
