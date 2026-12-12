using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia.Controls.Notifications;
using AzrngTools.Models;
using AzrngTools.Utils.Events;
using AzrngTools.ViewModels;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
using Ursa.Controls;

namespace AzrngTools.Views
{
    public partial class MainWindow : UrsaWindow, IScopedDependency
    {
        public MainWindow()
        {
            InitializeComponent();
            var viewModel = App.Current.Services.GetRequiredService<MainWindowViewModel>();
            DataContext = viewModel;
            AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel);
            Opened += OnWindowOpened;
            Closed += OnWindowClosed;

            // 处理消息  在首页保存通知页面信息
            WeakReferenceMessenger.Default.Register<MessageModel, string>(this, "Main", (r, m) =>
            {
                App.NotificationPage?.Show(new Avalonia.Controls.Notifications.Notification(m.Title, m.Message));
            });
        }

        private void OnWindowOpened(object? sender, System.EventArgs e)
        {
            // 启动耗时结算：只记首次打开（IsRunning 防重复），数据用于跟踪体积优化后的实机启动回归
            if (Program.StartupStopwatch.IsRunning)
            {
                Program.StartupStopwatch.Stop();
                AppLog.WriteMyLogs("性能检测",
                    $"应用启动到主窗口打开耗时 {Program.StartupStopwatch.ElapsedMilliseconds}ms");
            }

            // 恢复上次会话：回到上次打开的工具页并还原侧栏折叠状态（页面输入记忆由各页 VM 构造时自行恢复）
            if (DataContext is MainWindowViewModel mainViewModel)
            {
                mainViewModel.RestoreLastSession();
            }

            // 通知管理器随窗口打开创建（原实现挂在首页首次挂载时）：会话恢复直接落在工具页的场景，
            // 首次复制等反馈不再因 App.NotificationPage 未就绪而静默丢失
            // 全限定避免与 Ursa.Controls.WindowNotificationManager 歧义；属性类型以 App.axaml.cs 声明为准
            App.NotificationPage = new Avalonia.Controls.Notifications.WindowNotificationManager(this)
            {
                MaxItems = 3,
                Position = NotificationPosition.TopRight,
                // 通知避开标题栏及窗口圆角。
                Margin = new Avalonia.Thickness(0, 52, 8, 0),
            };
        }

        private void OnWindowClosed(object? sender, System.EventArgs e)
        {
            Opened -= OnWindowOpened;
            Closed -= OnWindowClosed;
        }

        private IInputElement? _searchReturnFocus;

        private void OnTitleSearchGettingFocus(object? sender, FocusChangingEventArgs e)
        {
            // 点击时由搜索流程直接接管焦点，取消搜索后才能回到点击前的控件。
            if (e.NavigationMethod == NavigationMethod.Pointer)
            {
                e.TryCancel();
            }
        }

        private void OnSearchButtonClick(object? sender, RoutedEventArgs e) => FocusSidebarSearch();

        private void FocusSidebarSearch()
        {
            if (DataContext is not MainWindowViewModel vm)
            {
                return;
            }

            if (!SidebarSearchBox.IsFocused && !SearchResultsList.IsKeyboardFocusWithin)
            {
                _searchReturnFocus = FocusManager?.GetFocusedElement();
            }

            vm.IsSidebarCollapsed = false;
            SidebarSearchBox.Focus();
            SidebarSearchBox.SelectAll();
        }

        private void OnWindowKeyDown(object? sender, KeyEventArgs e)
        {
            if (DataContext is not MainWindowViewModel vm)
            {
                return;
            }

            if (e.Key == Key.K && e.KeyModifiers == KeyModifiers.Control)
            {
                FocusSidebarSearch();
                e.Handled = true;
                return;
            }
            if (!SidebarSearchBox.IsFocused && !SearchResultsList.IsKeyboardFocusWithin)
            {
                return;
            }

            switch (e.Key)
            {
                case Key.Escape:
                    vm.SearchKeyword = string.Empty;
                    if (_searchReturnFocus?.Focus() != true)
                    {
                        PageHost.Focus();
                    }
                    _searchReturnFocus = null;
                    break;
                case Key.Up or Key.Down when !string.IsNullOrWhiteSpace(vm.SearchKeyword):
                    vm.MoveSearchCandidate(e.Key == Key.Down ? 1 : -1);
                    if (vm.CandidateIndex >= 0)
                    {
                        SearchResultsList.ScrollIntoView(vm.CandidateIndex);
                    }
                    break;
                case Key.Enter when vm.OpenSearchCandidate():
                    _searchReturnFocus = null;
                    PageHost.Focus();
                    break;
                default:
                    return;
            }
            e.Handled = true;
        }

        private void OnSearchResultTapped(object? sender, TappedEventArgs e)
        {
            if (e.Source is Control source && source.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is MenuBar menu
                && DataContext is MainWindowViewModel vm && vm.OpenSearchCandidate(menu))
            {
                _searchReturnFocus = null;
                PageHost.Focus();
                e.Handled = true;
            }
        }

    }
}
