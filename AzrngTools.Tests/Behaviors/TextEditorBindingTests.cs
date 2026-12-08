using System.ComponentModel;
using System.Runtime.CompilerServices;
using AzrngTools.Behaviors;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Headless;
using Avalonia.Input;
using Avaloniaedit = AvaloniaEdit;
using Xunit;
using Xunit.Abstractions;

namespace AzrngTools.Tests.Behaviors;

/// <summary>
/// TextEditorBinding 防抖同步回归：失焦/停用冲刷与脏标记作废的正确性；逐键成本计时仅输出不断言阈值。
/// </summary>
[Collection("AvaloniaHeadlessRegression")]
public class TextEditorBindingTests
{
    private readonly ITestOutputHelper _output;

    public TextEditorBindingTests(ITestOutputHelper output)
    {
        _output = output;
    }

    [Fact]
    public async Task Typing_ShouldNotSyncPerKeystroke_LostFocus_ShouldFlush()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(BindingTestApplication));
        var host = new BindingHost();

        await session.Dispatch(() =>
        {
            var (window, editor) = CreateBoundWindow(host);
            editor.Document.Insert(0, "typed-then-blur");

            // 防抖未到期：不逐键同步
            Assert.Null(host.Value);

            RaiseLostFocus(editor);

            // 失焦立即冲刷：命令按钮点击前的等价路径
            Assert.Equal("typed-then-blur", host.Value);
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ViewModelOverride_ShouldWinOverUnflushedTyping()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(BindingTestApplication));
        var host = new BindingHost();

        await session.Dispatch(() =>
        {
            var (window, editor) = CreateBoundWindow(host);
            editor.Document.Insert(0, "stale-typing");

            // ViewModel 覆盖时未冲刷的脏键入作废，双方收敛到新值（与旧逐键同步的最终一致语义相同）
            host.Value = "vm-overwritten";
            RaiseLostFocus(editor);

            Assert.Equal("vm-overwritten", editor.Text);
            Assert.Equal("vm-overwritten", host.Value);
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task Detach_ShouldFlushBeforePageNavigatesAway()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(BindingTestApplication));
        var host = new BindingHost();

        await session.Dispatch(() =>
        {
            var (window, editor) = CreateBoundWindow(host);
            editor.Document.Insert(0, "final-keystrokes");

            // 页面切走：冲刷最终状态，防缓存页面丢键入
            window.Content = new Panel();
            Assert.Equal("final-keystrokes", host.Value);
            window.Close();
        }, CancellationToken.None);
    }

    [Fact]
    public async Task ProgrammaticSet_SameLength_ShouldApply()
    {
        await using var session = HeadlessUnitTestSession.StartNew(typeof(BindingTestApplication));
        var host = new BindingHost();

        await session.Dispatch(() =>
        {
            var (window, editor) = CreateBoundWindow(host);
            host.Value = "aaaaaaaaaa";
            host.Value = "bbbbbbbbbb";

            Assert.Equal("bbbbbbbbbb", editor.Text);
            window.Close();
        }, CancellationToken.None);
    }

    private static (Window Window, Avaloniaedit.TextEditor Editor) CreateBoundWindow(BindingHost host)
    {
        var editor = new Avaloniaedit.TextEditor();
        editor.Bind(TextEditorBinding.TextProperty, new Binding(nameof(BindingHost.Value))
        {
            Source = host,
            Mode = BindingMode.TwoWay
        });
        var window = new Window { Content = editor };
        window.Show();
        window.UpdateLayout();
        return (window, editor);
    }

    private static void RaiseLostFocus(Avaloniaedit.TextEditor editor)
    {
        editor.RaiseEvent(new FocusChangedEventArgs(InputElement.LostFocusEvent) { Source = editor });
    }

    /// <summary>INPC 宿主，等价页面 ViewModel 的输入属性（初值 null，与页面 VM 字段默认一致）。</summary>
    private sealed class BindingHost : INotifyPropertyChanged
    {
        private string? _value;

        public event PropertyChangedEventHandler? PropertyChanged;

        public string? Value
        {
            get => _value;
            set
            {
                if (_value == value)
                {
                    return;
                }

                _value = value;
                OnPropertyChanged();
            }
        }

        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private sealed class BindingTestApplication : Avalonia.Application
    {
    }
}
