using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ShellProto;

/// <summary>
/// 原型主窗口与侧栏搜索的键盘交互。
/// </summary>
public partial class MainWindow : Ursa.Controls.UrsaWindow
{
    private IInputElement? _previousFocus;

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnSearchKey, RoutingStrategies.Tunnel);
    }

    private void OnSearchKey(object? sender, KeyEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }
        if (e.Key == Key.K && e.KeyModifiers == KeyModifiers.Control)
        {
            FocusSearch(vm);
        }
        else if (SearchBox.IsFocused || Matches.IsKeyboardFocusWithin)
        {
            switch (e.Key)
            {
                case Key.Escape:
                    vm.SearchKeyword = string.Empty;
                    if (_previousFocus?.Focus() != true)
                    {
                        PageHeading.Focus();
                    }
                    _previousFocus = null;
                    break;
                case Key.Enter when vm.OpenCandidate():
                    _previousFocus = null;
                    PageHeading.Focus();
                    break;
                case Key.Up or Key.Down when vm.SearchResults.Length > 0:
                    vm.CandidateIndex = Math.Clamp(vm.CandidateIndex + (e.Key == Key.Down ? 1 : -1), 0, vm.SearchResults.Length - 1);
                    Matches.ScrollIntoView(vm.CandidateIndex);
                    break;
                default: return;
            }
        }
        else return;
        e.Handled = true;
    }

    private void OnResultTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Control source && source.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is MenuItem tool
            && DataContext is MainWindowViewModel vm)
        {
            vm.OpenToolCommand.Execute(tool);
            _previousFocus = null;
            PageHeading.Focus();
            e.Handled = true;
        }
    }

    private void OnSearchButtonClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            FocusSearch(vm);
        }
    }

    private void FocusSearch(MainWindowViewModel vm)
    {
        if (!SearchBox.IsFocused && !Matches.IsKeyboardFocusWithin)
        {
            _previousFocus = FocusManager?.GetFocusedElement();
        }
        vm.IsSidebarCollapsed = false;
        SearchBox.Focus();
        SearchBox.SelectAll();
    }
}
