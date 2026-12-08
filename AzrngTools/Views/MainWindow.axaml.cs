using Avalonia.Controls;
using Avalonia.Input;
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
            this.DataContext = App.Current.Services.GetRequiredService<MainWindowViewModel>();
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
                // 右上角通知下移避开无边框窗口的 52px 标题栏与圆角（原因同原首页实现）
                Margin = new Avalonia.Thickness(0, 60, 8, 0),
            };
        }

        private void OnWindowClosed(object? sender, System.EventArgs e)
        {
            Opened -= OnWindowOpened;
            Closed -= OnWindowClosed;
        }

        private ListBox? _lastNavListBox;

        // 键盘快捷流（纯视图交互，不含业务逻辑）：Ctrl+K 聚焦侧栏搜索并全选，
        // Esc 在搜索框聚焦时清空关键词（经双向绑定走既有防抖过滤链路）
        private void OnWindowKeyDown(object? sender, KeyEventArgs e)
        {
            if (DataContext is not MainWindowViewModel)
            {
                return;
            }

            if (e.Key == Key.K && e.KeyModifiers.HasFlag(KeyModifiers.Control))
            {
                SidebarSearchBox.Focus();
                SidebarSearchBox.SelectAll();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape && SidebarSearchBox.IsFocused)
            {
                SidebarSearchBox.Text = string.Empty;
                e.Handled = true;
            }
        }

        private void OnGroupListBoxSelectionChanged(object? sender, SelectionChangedEventArgs e)
        {
            if (sender is not ListBox listBox || DataContext is not MainWindowViewModel vm)
            {
                return;
            }

            // 各分组使用独立的 ListBox 维护选中状态；切换到其他分组时需清空上一组的选中，
            // 否则回到原分组再次点击已选中项时 ListBox 不触发 SelectionChanged，导致页面切不回去。
            // 清空时 SelectedItem 变为 null，反向触发本方法不会匹配到 MenuBar，因此安全。
            if (!ReferenceEquals(_lastNavListBox, listBox))
            {
                if (_lastNavListBox is { } previous)
                {
                    previous.SelectedIndex = -1;
                }

                _lastNavListBox = listBox;
            }

            if (listBox.SelectedItem is MenuBar menu && !ReferenceEquals(vm.SelectedListItem, menu))
            {
                vm.SelectMenuCommand.Execute(menu);
            }
        }
    }
}
