using System.Xml;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;

namespace AzrngTools.Behaviors;

/// <summary>保留 AvaloniaEdit 的 JSON 语法规则，并使用当前应用主题的颜色。</summary>
public sealed class JsonEditorHighlighting
{
    /// <summary>启用随主题切换的 JSON 高亮。</summary>
    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<JsonEditorHighlighting, TextEditor, bool>("IsEnabled");

    private static readonly (string Name, string BrushKey)[] Colors =
    [
        ("FieldName", "Brush.Code.Property"),
        ("String", "Brush.Code.String"),
        ("Number", "Brush.Code.Number"),
        ("Bool", "Brush.Code.Literal"),
        ("Null", "Brush.Code.Literal"),
        ("Punctuation", "Brush.Text.Primary")
    ];

    static JsonEditorHighlighting()
    {
        IsEnabledProperty.Changed.AddClassHandler<TextEditor>((editor, e) =>
        {
            if (e.NewValue is true)
            {
                editor.AttachedToVisualTree += OnAttached;
                editor.ActualThemeVariantChanged += OnThemeChanged;
                if (editor.IsAttachedToVisualTree())
                {
                    ApplyColors(editor);
                }
            }
            else
            {
                editor.AttachedToVisualTree -= OnAttached;
                editor.ActualThemeVariantChanged -= OnThemeChanged;
                editor.SyntaxHighlighting = null;
            }
        });
    }

    /// <summary>读取编辑器的高亮选项。</summary>
    public static bool GetIsEnabled(AvaloniaObject element) => element.GetValue(IsEnabledProperty);

    /// <summary>设置编辑器的高亮选项。</summary>
    public static void SetIsEnabled(AvaloniaObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    private static void OnAttached(object? sender, VisualTreeAttachmentEventArgs e)
    {
        ApplyColors((TextEditor)sender!);
    }

    private static void OnThemeChanged(object? sender, EventArgs e)
    {
        if (sender is TextEditor editor && editor.IsAttachedToVisualTree())
        {
            ApplyColors(editor);
        }
    }

    private static void ApplyColors(TextEditor editor)
    {
        // 单独载入定义，避免更改 HighlightingManager 的全局缓存并影响其他编辑器。
        using var resource = typeof(HighlightingManager).Assembly
            .GetManifestResourceStream("AvaloniaEdit.Highlighting.Resources.Json.xshd");
        if (resource is null)
        {
            editor.SyntaxHighlighting = HighlightingManager.Instance.GetDefinition("Json");
            return;
        }

        using var reader = XmlReader.Create(resource);
        var definition = HighlightingLoader.Load(reader, HighlightingManager.Instance);
        foreach (var (name, key) in Colors)
        {
            if (definition.GetNamedColor(name) is { } color
                && editor.TryFindResource(key, editor.ActualThemeVariant, out var resourceValue)
                && resourceValue is ISolidColorBrush brush)
            {
                color.Foreground = new SimpleHighlightingBrush(brush.Color);
            }
        }
        editor.SyntaxHighlighting = definition;
    }
}
