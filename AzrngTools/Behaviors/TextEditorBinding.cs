using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using AvaloniaEdit;
using AzrngTools.Utils;

namespace AzrngTools.Behaviors;

/// <summary>
/// TextEditor 与 ViewModel 字符串属性的双向绑定行为。
/// 编辑器 → ViewModel 方向按「键入停止 200ms 同步一次 / 失焦立即同步」防抖：
/// 每次取全文是 O(n)，逐键同步会把 2MB 文本的每个按键变成一次全文物化；
/// 命令按钮点击必先使编辑器失焦（按钮默认 Focusable），失焦冲刷保证命令读到的永远是最新文本。
/// ViewModel → 编辑器 方向保持即时应用（粘贴/格式化结果回填等低频路径）。
/// </summary>
public sealed class TextEditorBinding
{
    /// <summary>键入停止后冲刷到 ViewModel 的防抖时长。</summary>
    internal static readonly TimeSpan SyncDebounceDelay = TimeSpan.FromMilliseconds(200);

    public static readonly AttachedProperty<string?> TextProperty =
        AvaloniaProperty.RegisterAttached<TextEditorBinding, TextEditor, string?>(
            "Text",
            // 空编辑器初始化时也要触发属性变更，确保后续输入能订阅并回写到 ViewModel。
            defaultValue: string.Empty,
            defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    private static readonly AttachedProperty<bool> IsSubscribedProperty =
        AvaloniaProperty.RegisterAttached<TextEditorBinding, TextEditor, bool>("IsSubscribed");

    private static readonly AttachedProperty<bool> IsUpdatingProperty =
        AvaloniaProperty.RegisterAttached<TextEditorBinding, TextEditor, bool>("IsUpdating");

    // 每编辑器的防抖状态（脏标记 + UI 线程定时器），挂在附加属性上随控件生命周期存亡。
    private static readonly AttachedProperty<EditorSyncState?> SyncStateProperty =
        AvaloniaProperty.RegisterAttached<TextEditorBinding, TextEditor, EditorSyncState?>("SyncState");

    static TextEditorBinding()
    {
        TextProperty.Changed.AddClassHandler<TextEditor>(OnTextPropertyChanged);
    }

    public static string? GetText(AvaloniaObject element) => element.GetValue(TextProperty);

    public static void SetText(AvaloniaObject element, string? value) => element.SetCurrentValue(TextProperty, value);

    private static bool GetIsSubscribed(AvaloniaObject element) => element.GetValue(IsSubscribedProperty);

    private static void SetIsSubscribed(AvaloniaObject element, bool value) => element.SetValue(IsSubscribedProperty, value);

    private static bool GetIsUpdating(AvaloniaObject element) => element.GetValue(IsUpdatingProperty);

    private static void SetIsUpdating(AvaloniaObject element, bool value) => element.SetValue(IsUpdatingProperty, value);

    private static EditorSyncState GetSyncState(TextEditor editor)
    {
        var state = editor.GetValue(SyncStateProperty);
        if (state is null)
        {
            state = new EditorSyncState(editor);
            editor.SetValue(SyncStateProperty, state);
        }

        return state;
    }

    private static void OnTextPropertyChanged(TextEditor editor, AvaloniaPropertyChangedEventArgs args)
    {
        EnsureSubscribed(editor);

        if (GetIsUpdating(editor))
        {
            return;
        }

        var newText = args.NewValue as string ?? string.Empty;
        if (string.Equals(editor.Text, newText, StringComparison.Ordinal))
        {
            return;
        }

        // ViewModel 即将整体覆盖编辑器内容；尚未冲刷的脏键入一并作废，
        // 与旧逐键同步语义一致（粘贴/清空最终就是编辑器所见值），避免脏定时器稍后把覆盖结果改回旧文本。
        CancelPendingSync(editor);

        var caretOffset = editor.CaretOffset;
        SetIsUpdating(editor, true);
        editor.Text = newText;
        editor.CaretOffset = Math.Min(caretOffset, editor.Text?.Length ?? 0);
        SetIsUpdating(editor, false);
    }

    private static void EnsureSubscribed(TextEditor editor)
    {
        if (GetIsSubscribed(editor))
        {
            return;
        }

        editor.TextChanged += OnEditorTextChanged;
        editor.LostFocus += OnEditorLostFocus;
        editor.DetachedFromVisualTree += OnEditorDetached;
        SetIsSubscribed(editor, true);
    }

    private static void OnEditorTextChanged(object? sender, EventArgs args)
    {
        if (sender is not TextEditor editor || GetIsUpdating(editor))
        {
            return;
        }

        // 逐键只置脏标记并重启防抖：O(1)，不物化全文。
        GetSyncState(editor).ScheduleFlush();
    }

    private static void OnEditorLostFocus(object? sender, RoutedEventArgs args)
    {
        if (sender is TextEditor editor)
        {
            Flush(editor);
        }
    }

    private static void OnEditorDetached(object? sender, VisualTreeAttachmentEventArgs args)
    {
        // 页面切走时同步最终状态，防止脏窗口内的键入在缓存页面上丢失。
        if (sender is TextEditor editor)
        {
            Flush(editor);
        }
    }

    /// <summary>把编辑器当前全文冲刷到绑定属性；无脏标记时为 O(1) 空操作。</summary>
    private static void Flush(TextEditor editor)
    {
        var state = editor.GetValue(SyncStateProperty);
        if (state is null || !state.IsDirty)
        {
            return;
        }

        // 先清脏再冲刷：调度器里已过期的迟到回调会因脏标记已清而空转。
        state.IsDirty = false;
        if (GetIsUpdating(editor))
        {
            return;
        }

        SetIsUpdating(editor, true);
        SetText(editor, editor.Text);
        SetIsUpdating(editor, false);
    }

    private static void CancelPendingSync(TextEditor editor)
    {
        editor.GetValue(SyncStateProperty)?.Cancel();
    }

    /// <summary>单编辑器防抖状态：脏标记 + 防抖调度器；冲刷封送回 UI 线程（属性写入有线程校验）。</summary>
    private sealed class EditorSyncState
    {
        private readonly TextEditor _editor;
        private readonly DebouncedActionDispatcher _dispatcher;
        private readonly Action _flush;

        public EditorSyncState(TextEditor editor)
        {
            _editor = editor;
            _dispatcher = new DebouncedActionDispatcher(SyncDebounceDelay);
            _flush = FlushOnAnyThread;
        }

        public bool IsDirty;

        public void ScheduleFlush()
        {
            IsDirty = true;
            _dispatcher.Debounce(_flush);
        }

        public void Cancel() => IsDirty = false;

        private void FlushOnAnyThread()
        {
            if (Dispatcher.UIThread.CheckAccess())
            {
                Flush(_editor);
                return;
            }

            Dispatcher.UIThread.Post(() => Flush(_editor));
        }
    }
}
