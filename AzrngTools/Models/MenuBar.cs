using CommunityToolkit.Mvvm.ComponentModel;

namespace AzrngTools.Models;

/// <summary>
/// 菜单
/// </summary>
public partial class MenuBar : ObservableObject
{
    public MenuBar() { }

    public MenuBar(string title, Type menuType, string toolTip = "")
    {
        Title = title;
        ToolTip = toolTip;
        MenuType = menuType;
    }

    /// <summary>
    /// 标题
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 菜单类型
    /// </summary>
    public Type? MenuType { get; set; }

    /// <summary>
    /// 悬浮的值
    /// </summary>
    public string ToolTip { get; set; } = string.Empty;

    /// <summary>精确匹配的搜索别名，不改变菜单显示名称。</summary>
    public string[] SearchAliases { get; init; } = [];

    /// <summary>侧栏和首页入口使用的线形图标路径。</summary>
    public string IconPath { get; set; } = "M4 4H16V16H4Z M7 8H13 M7 12H13";

    /// <summary>
    /// 子项
    /// </summary>
    public List<MenuBar> Child { get; set; } = [];

    [ObservableProperty]
    private bool _isExpanded;

    [ObservableProperty]
    private bool _isCurrent;
}

/// <summary>首页工具分类的一行。</summary>
public sealed record HomeToolGroupRow(IReadOnlyList<MenuBar> Groups);
