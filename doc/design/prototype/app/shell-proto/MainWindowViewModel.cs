using Avalonia.Controls;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ShellProto;

/// <summary>应用壳原型使用的菜单项。</summary>
public partial class MenuItem(string title, string? icon = null) : ObservableObject
{
    public string Title { get; } = title;
    public Geometry? Icon { get; } = icon is null ? null : Geometry.Parse(icon);
    public IReadOnlyList<MenuItem> Child { get; init; } = [];

    [ObservableProperty] private bool _isExpanded;
    [ObservableProperty] private bool _isActive;
}

public sealed record QuickTool(MenuItem Menu, string Description);
public sealed record HomeRow(IReadOnlyList<MenuItem> Groups);

/// <summary>使用模拟工具数据演示首页、导航和两种典型工具页。</summary>
public partial class MainWindowViewModel : ObservableObject
{
    public MainWindowViewModel()
    {
        var json = new MenuItem("JSON 格式化", "M7 3H5L4 5V8L2 10L4 12V15L5 17H7 M13 3H15L16 5V8L18 10L16 12V15L15 17H13");
        var guid = new MenuItem("GUID 生成器", "M7 3L5 17 M14 3L12 17 M3 8H17 M2 13H16");
        var url = new MenuItem("URL 编码解码", "M8 12L12 8 M6 9L4 11A3 3 0 0 0 8 16L10 14 M10 6L12 4A3 3 0 0 1 16 8L14 10");

        GroupMenuItems =
        [
            new MenuItem("网络与接口", "M3 4H17V15H3Z M7 8L9 10L7 12 M11 12H14")
            { Child = MakeTools("接口调试") },
            new MenuItem("文档工具", "M5 2H12L16 6V18H5Z M12 2V6H16 M8 10H13 M8 13H13")
            { Child = MakeTools("PDF 管理", "Word 转 Markdown") },
            new MenuItem("图片工具", "M3 4H17V16H3Z M5 14L9 9L12 12L14 10L17 14 M13 7H14")
            { Child = MakeTools("图片无损压缩") },
            new MenuItem("生成类工具", "M10 2V6 M10 14V18 M2 10H6 M14 10H18 M5 5L7 7 M13 13L15 15 M15 5L13 7 M7 13L5 15")
            { Child = [guid, ..MakeTools("HASH", "HMAC HASH", "AES", "DES", "SM4", "RSA", "JSON Schema 生成", "JSON 转 C# 实体类", "密码生成器")] },
            new MenuItem("编码 / 解码类工具", "M7 5L2 10L7 15 M13 5L18 10L13 15 M11 4L9 16")
            { Child = [..MakeTools("BASE64 文本", "Base64 转图片"), url, ..MakeTools("Unicode 编码解码", "十六进制转换", "繁简体转换", "JWT 解码器", "Gzip 编码解码", "编码解码")] },
            new MenuItem("格式化类工具", "M3 5H17 M3 10H13 M3 15H15")
            { Child = [new MenuItem("文本压缩"), json, ..MakeTools("SQL 操作", "XML 转 HTML", "JSON/YAML/XML/ENV 互转", "正则表达式测试", "字数统计", "人民币大写转换", "MIME 类型查询")] },
            new MenuItem("其他", "M4 10H5 M9 10H10 M14 10H15")
            { Child = MakeTools("Unix 时间戳", "翻译") },
            new MenuItem("系统设置", "M10 2A8 8 0 1 1 10 18A8 8 0 0 1 10 2 M10 9V14 M10 6V7")
            { Child = MakeTools("关于") },
        ];
        QuickTools =
        [
            new(json, "格式化、压缩和转义 JSON"),
            new(guid, "生成并复制唯一标识符"),
            new(url, "处理网址中的特殊字符"),
        ];
        HomeRows = GroupMenuItems.Chunk(3).Select(groups => new HomeRow(groups)).ToArray();
    }

    public IReadOnlyList<MenuItem> GroupMenuItems { get; }
    public IReadOnlyList<HomeRow> HomeRows { get; }
    public IReadOnlyList<QuickTool> QuickTools { get; }
    public string SearchPlaceholder => $"搜索 {GroupMenuItems.Sum(group => group.Child.Count)} 个工具";

    [ObservableProperty] private string _searchKeyword = string.Empty;
    [ObservableProperty] private bool _isSidebarCollapsed;
    [ObservableProperty] private MenuItem[] _searchResults = [];
    [ObservableProperty] private int _candidateIndex = -1;
    [ObservableProperty] private string _currentPageTitle = "工具箱";

    public bool ShowMatches => !IsSidebarCollapsed && !string.IsNullOrWhiteSpace(SearchKeyword);
    public bool ShowGroups => !IsSidebarCollapsed && !ShowMatches;
    public string SearchSummary => SearchResults.Length == 0 ? "未找到匹配的工具" : $"已匹配 {SearchResults.Length} 个工具";

    public bool IsHome => CurrentPageTitle == "工具箱";
    public bool IsJson => CurrentPageTitle == "JSON 格式化";
    public bool IsPdf => CurrentPageTitle == "PDF 管理";
    public string DemoJsonSource => """{"tool":"AzrngTools","items":35,"ready":true}""";

    [ObservableProperty] private bool _isDemoJsonFormatted;
    [ObservableProperty] private bool _hasDemoPdf;
    [ObservableProperty] private bool _exportDemoImages = true;
    [ObservableProperty] private string _demoPdfFile = "尚未选择文件";
    [ObservableProperty] private string _demoPdfOutput = string.Empty;
    [ObservableProperty] private string _demoPdfStatus = string.Empty;

    public GridLength SidebarWidth => IsSidebarCollapsed ? new(64) : new(224);
    public string SidebarToggleIconPath => IsSidebarCollapsed ? "M8 4L14 10L8 16" : "M12 4L6 10L12 16";

    public bool OpenCandidate()
    {
        if (CandidateIndex < 0 || CandidateIndex >= SearchResults.Length)
        {
            return false;
        }

        OpenTool(SearchResults[CandidateIndex]);
        return true;
    }

    [RelayCommand]
    private void FormatDemoJson() => IsDemoJsonFormatted = true;

    [RelayCommand]
    private void LoadDemoPdf()
    {
        HasDemoPdf = true;
        DemoPdfFile = "接口文档.pdf · 12 页";
        DemoPdfOutput = "接口文档.md";
        DemoPdfStatus = string.Empty;
    }

    [RelayCommand]
    private void ExportDemoPdf()
    {
        if (!HasDemoPdf || string.IsNullOrWhiteSpace(DemoPdfOutput))
        {
            return;
        }
        DemoPdfStatus = $"转换完成 · {DemoPdfOutput} · 4 个标题 · {(ExportDemoImages ? "2 张配图" : "仅导出文字")}";
    }

    [RelayCommand]
    private void OpenTool(MenuItem tool)
    {
        foreach (var group in GroupMenuItems)
        {
            foreach (var item in group.Child)
            {
                item.IsActive = ReferenceEquals(item, tool);
            }
            group.IsExpanded = group.Child.Contains(tool);
        }
        CurrentPageTitle = tool.Title;
        SearchKeyword = string.Empty;
    }

    [RelayCommand]
    private void GoHome()
    {
        foreach (var tool in GroupMenuItems.SelectMany(group => group.Child))
        {
            tool.IsActive = false;
        }
        CurrentPageTitle = "工具箱";
        SearchKeyword = string.Empty;
    }

    [RelayCommand]
    private void ToggleSidebar() => IsSidebarCollapsed = !IsSidebarCollapsed;

    partial void OnIsSidebarCollapsedChanged(bool value)
    {
        OnPropertyChanged(nameof(SidebarWidth));
        OnPropertyChanged(nameof(SidebarToggleIconPath));
        OnPropertyChanged(nameof(ShowMatches));
        OnPropertyChanged(nameof(ShowGroups));
    }

    partial void OnSearchKeywordChanged(string value)
    {
        var keyword = value.Trim().Replace(" ", string.Empty);
        SearchResults = keyword.Length == 0 ? [] : GroupMenuItems
            .SelectMany(group => group.Child.Where(item =>
                group.Title.Replace(" ", string.Empty).Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                item.Title.Replace(" ", string.Empty).Contains(keyword, StringComparison.OrdinalIgnoreCase))).ToArray();
        CandidateIndex = SearchResults.Length > 0 ? 0 : -1;
        OnPropertyChanged(nameof(ShowMatches));
        OnPropertyChanged(nameof(ShowGroups));
        OnPropertyChanged(nameof(SearchSummary));
    }

    partial void OnCurrentPageTitleChanged(string value)
    {
        OnPropertyChanged(nameof(IsHome));
        OnPropertyChanged(nameof(IsJson));
        OnPropertyChanged(nameof(IsPdf));
    }

    private static MenuItem[] MakeTools(params string[] titles) => titles.Select(title => new MenuItem(title)).ToArray();
}
