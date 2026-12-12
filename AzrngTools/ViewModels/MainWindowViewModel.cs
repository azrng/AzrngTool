using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using AzrngTools.Services;
using AzrngTools.Utils;
using AzrngTools.ViewModels.Encode;
using AzrngTools.ViewModels.Encrypts;
using AzrngTools.ViewModels.Format;
using AzrngTools.ViewModels.Image;
using AzrngTools.ViewModels.Network;
using AzrngTools.ViewModels.Other;
using AzrngTools.ViewModels.Pdf;
using AzrngTools.ViewModels.Setting;
using AzrngTools.ViewModels.TextHandle;
using AzrngTools.ViewModels.Word;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;

namespace AzrngTools.ViewModels;

/// <summary>
/// 主窗口视图模型。
/// </summary>
public partial class MainWindowViewModel : ViewModelBase
{
    /// <summary>主窗口会话存档的页面标识：上次打开页面与侧栏折叠状态（DES-SETTINGS-002）。</summary>
    private const string PageId = "main-window";

    private const int MaxCommonEntryCount = 3;

    private static readonly Type[] DefaultCommonToolTypes =
    [
        typeof(JsonPageViewModel),
        typeof(GuidShowPageViewModel),
        typeof(UrlEncodePageViewModel)
    ];

    private readonly IServiceProvider _serviceProvider;
    private readonly IThemePreferenceService _themePreferenceService;
    private readonly IToolUsageStatsService _toolUsageStatsService;
    private readonly IPageInputStoreService _pageInputStore;
    private readonly Dictionary<string, MenuBar> _toolMenuLookup = new(StringComparer.Ordinal);
    // 连续输入时合并候选更新，确认和方向键仍读取最新文本。
    private readonly DebouncedActionDispatcher _searchDebouncer = new(TimeSpan.FromMilliseconds(250));
    private string? _appliedSearch;

    /// <summary>
    /// 页面 ViewModel 缓存：同一工具页复用同一实例，避免每次切换重建整个页面对象图导致卡顿。
    /// </summary>
    private readonly Dictionary<Type, object> _pageCache = new();

    // 启动恢复完成前不提交会话存档：ctor 的初始首页选中不得覆盖上次会话记录
    private bool _sessionSaveEnabled;

    private List<MenuBar> _allRootMenus = [];
    private List<MenuBar> _allGroupMenus = [];
    private MenuBar? _homeMenu;
    private MenuBar? _currentSidebarItem;

    public MainWindowViewModel(
        IServiceProvider serviceProvider,
        IToolUsageStatsService toolUsageStatsService,
        IThemePreferenceService themePreferenceService,
        IPageInputStoreService pageInputStore)
    {
        _serviceProvider = serviceProvider;
        _toolUsageStatsService = toolUsageStatsService;
        _themePreferenceService = themePreferenceService;
        _pageInputStore = pageInputStore;

        CreateMenuBars();
        BuildToolLookup();
        RootMenuItems = new ObservableCollection<MenuBar>(BuildCommonEntries(string.Empty));
        GroupMenuItems = new ObservableCollection<MenuBar>(_allGroupMenus);
        HomeGroupRows = _allGroupMenus.Chunk(3).Select(groups => new HomeToolGroupRow(groups)).ToArray();
        foreach (var group in GroupMenuItems)
        {
            group.PropertyChanged += OnGroupPropertyChanged;
        }

        AppTitle = "AzrngTools";
        TotalToolCount = _allGroupMenus.Sum(group => group.Child?.Count ?? 0);
        CategoryCount = _allGroupMenus.Count;
        ApplyMenuFilter();

        // 主题切换由 Ursa ThemeToggleButton 直接驱动应用主题变体，
        // 这里监听实际变体变化把用户选择持久化，替代原先由开关命令承担的职责
        if (Application.Current is { } currentApp)
        {
            currentApp.ActualThemeVariantChanged += OnActualThemeVariantChanged;
        }

        SelectedListItem = _homeMenu is null
            ? RootMenuItems.FirstOrDefault()
            : CloneMenu(_homeMenu);
    }

    [ObservableProperty]
    private ObservableCollection<MenuBar> _rootMenuItems = [];

    [ObservableProperty]
    private ObservableCollection<MenuBar> _groupMenuItems = [];

    public IReadOnlyList<HomeToolGroupRow> HomeGroupRows { get; }

    [ObservableProperty]
    private MenuBar? _selectedListItem;

    [ObservableProperty]
    private object? _currentPage;

    [ObservableProperty]
    private string _searchKeyword = string.Empty;

    [ObservableProperty]
    private MenuBar[] _searchResults = [];

    [ObservableProperty]
    private int _candidateIndex = -1;

    public bool ShowSearchResults => !IsSidebarCollapsed && !string.IsNullOrEmpty(_appliedSearch);
    public bool ShowNavigationGroups => !IsSidebarCollapsed && !ShowSearchResults;
    public bool IsHomeSelected => SelectedListItem?.MenuType == typeof(OverviewPageViewModel);
    public string SearchPlaceholder => $"搜索 {TotalToolCount} 个工具";

    [ObservableProperty]
    private string _appTitle = string.Empty;

    [ObservableProperty]
    private string _currentPageTitle = string.Empty;

    [ObservableProperty]
    private string _currentPageSubtitle = string.Empty;

    [ObservableProperty]
    private int _totalToolCount;

    [ObservableProperty]
    private int _visibleToolCount;

    [ObservableProperty]
    private int _categoryCount;

    [ObservableProperty]
    private string _searchSummary = string.Empty;

    [ObservableProperty]
    private bool _isSidebarCollapsed;

    public GridLength SidebarWidth => IsSidebarCollapsed ? new GridLength(64) : new GridLength(224);

    public string SidebarToggleIconPath => IsSidebarCollapsed
        ? "M8 4L14 10L8 16"
        : "M12 4L6 10L12 16";

    private void CreateMenuBars()
    {
        var menus = new List<MenuBar>
        {
            new("首页", typeof(OverviewPageViewModel)),
            new MenuBar
            {
                Title = "网络与接口",
                IconPath = "M3 4H17V15H3Z M7 8L9 10L7 12 M11 12H14",
                Child =
                [
                    new MenuBar("接口调试", typeof(ApiRequestPageViewModel))
                ]
            },
            new MenuBar
            {
                Title = "文档工具",
                IconPath = "M5 2H12L16 6V18H5Z M12 2V6H16 M8 10H13 M8 13H13",
                Child =
                [
                    new MenuBar("PDF管理", typeof(PdfManagementPageViewModel)),
                    new MenuBar("Word转Markdown", typeof(WordMarkdownPageViewModel))
                ]
            },
            new MenuBar
            {
                Title = "图片工具",
                IconPath = "M3 4H17V16H3Z M5 14L9 9L12 12L14 10L17 14 M13 7H14",
                Child =
                [
                    new MenuBar("图片无损压缩", typeof(ImageCompressPageViewModel))
                ]
            },
            new MenuBar
            {
                Title = "生成类工具",
                IconPath = "M10 2V6 M10 14V18 M2 10H6 M14 10H18 M5 5L7 7 M13 13L15 15 M15 5L13 7 M7 13L5 15",
                Child =
                [
                    new MenuBar("GUID生成器", typeof(GuidShowPageViewModel), "生成并复制唯一标识符")
                    {
                        IconPath = "M7 3L5 17 M14 3L12 17 M3 8H17 M2 13H16"
                    },
                    new MenuBar("HASH", typeof(HashPageViewModel)),
                    new MenuBar("HMAC HASH", typeof(HmacHashPageViewModel)),
                    new MenuBar("AES", typeof(AesEncryptPageViewModel)),
                    new MenuBar("DES", typeof(DesEncryptPageViewModel)),
                    new MenuBar("SM4", typeof(Sm4EncryptPageViewModel)),
                    new MenuBar("RSA", typeof(RsaEncryptPageViewModel)),
                    new MenuBar("Json Schema生成", typeof(JsonSchemaPageViewModel)),
                    new MenuBar("JSON转C#实体类", typeof(JsonToCsharpPageViewModel)),
                    new MenuBar("密码生成器", typeof(PasswordGeneratorPageViewModel))
                ]
            },
            new MenuBar
            {
                Title = "编码/解码类工具",
                IconPath = "M7 5L2 10L7 15 M13 5L18 10L13 15 M11 4L9 16",
                Child =
                [
                    new MenuBar("BASE64文本", typeof(Base64EncodePageViewModel)),
                    new MenuBar("Base64转图片", typeof(Base64ToImagePageViewModel)),
                    new MenuBar("URL编码解码", typeof(UrlEncodePageViewModel), "处理网址中的特殊字符")
                    {
                        IconPath = "M8 12L12 8 M6 9L4 11A3 3 0 0 0 8 16L10 14 M10 6L12 4A3 3 0 0 1 16 8L14 10"
                    },
                    new MenuBar("Unicode编码解码", typeof(UnicodeEncodePageViewModel)),
                    new MenuBar("十六进制转换", typeof(HexEncodePageViewModel)),
                    new MenuBar("繁简体转换", typeof(ChineseConvertPageViewModel)),
                    new MenuBar("JWT解码器", typeof(JwtEncodePageViewModel)),
                    new MenuBar("Gzip编码解码", typeof(GzipEncodePageViewModel)),
                    new MenuBar("编码解码", typeof(EncodePageViewModel))
                ]
            },
            new MenuBar
            {
                Title = "格式化类工具",
                IconPath = "M3 5H17 M3 10H13 M3 15H15",
                Child =
                [
                    new MenuBar("文本压缩", typeof(StringPageViewModel)),
                    new MenuBar("JSON格式化", typeof(JsonPageViewModel), "格式化、压缩和转义 JSON")
                    {
                        IconPath = "M7 3H5L4 5V8L2 10L4 12V15L5 17H7 M13 3H15L16 5V8L18 10L16 12V15L15 17H13"
                    },
                    new MenuBar("SQL操作", typeof(SqlFormatPageViewModel)),
                    new MenuBar("XML转HTML", typeof(XmlToHtmlPageViewModel)),
                    new MenuBar("JSON/YAML/XML/ENV互转", typeof(JsonYamlXmlPageViewModel)),
                    new MenuBar("正则表达式测试", typeof(RegexAnalysisViewModel)),
                    new MenuBar("字数统计", typeof(WordCountPageViewModel)),
                    new MenuBar("人民币大写转换", typeof(RMBConvertPageViewModel)),
                    new MenuBar("MIME类型查询", typeof(MimeQueryPageViewModel))
                ]
            },
            new MenuBar
            {
                Title = "其他",
                IconPath = "M4 10H5 M9 10H10 M14 10H15",
                Child =
                [
                    new MenuBar("Unix时间戳", typeof(UnixTimestampPageViewModel)),
                    new MenuBar("翻译", typeof(TranslatorPageViewModel))
                ]
            },
            new MenuBar
            {
                Title = "系统设置",
                IconPath = "M10 2A8 8 0 1 1 10 18A8 8 0 0 1 10 2 M10 9V14 M10 6V7",
                Child =
                [
                    // 硬件指纹采集已随 Common.Windows.Core 包移除而停用（体积优化），页面暂时隐藏；
                    // 恢复时还原 csproj 包引用与 HardwareInfoCacheService 采集逻辑后取消注释
                    // new MenuBar("硬件信息", typeof(HardwarePageViewModel)),
                    new MenuBar("关于", typeof(AboutPageViewModel))
                ]
            }
        };

        _allRootMenus = menus.Where(menu => menu.MenuType is not null).ToList();
        _allGroupMenus = menus.Where(menu => menu.Child?.Count > 0).ToList();
        _homeMenu = _allRootMenus.FirstOrDefault(menu => menu.MenuType == typeof(OverviewPageViewModel));
    }

    private void BuildToolLookup()
    {
        _toolMenuLookup.Clear();

        foreach (var menu in _allRootMenus.Concat(_allGroupMenus.SelectMany(group => group.Child ?? [])))
        {
            if (menu.MenuType is null)
            {
                continue;
            }

            _toolMenuLookup[GetMenuKey(menu)] = menu;
        }
    }

    partial void OnSearchKeywordChanged(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            ApplyMenuFilter();
            return;
        }
        _searchDebouncer.Debounce(() => Dispatcher.UIThread.Post(ApplyMenuFilter));
    }

    partial void OnIsSidebarCollapsedChanged(bool value)
    {
        OnPropertyChanged(nameof(SidebarWidth));
        OnPropertyChanged(nameof(SidebarToggleIconPath));
        OnPropertyChanged(nameof(ShowSearchResults));
        OnPropertyChanged(nameof(ShowNavigationGroups));
        SaveSessionInputs();
    }

    [RelayCommand]
    private void ToggleSidebar()
    {
        IsSidebarCollapsed = !IsSidebarCollapsed;
    }

    [RelayCommand]
    private void SelectMenu(MenuBar menu)
    {
        if (menu?.MenuType is null)
        {
            return;
        }

        SelectedListItem = menu;
        SearchKeyword = string.Empty;
    }

    [RelayCommand]
    private void GoHome()
    {
        if (_homeMenu is null)
        {
            return;
        }

        SelectMenu(CloneMenu(_homeMenu));
    }

    private void ApplyMenuFilter()
    {
        var keyword = SearchKeyword.Trim();
        if (keyword == _appliedSearch)
        {
            return;
        }
        _appliedSearch = keyword;
        // 首页工具卡和普通侧栏共享完整分组，搜索只更新独立的候选列表。
        SearchResults = keyword.Length == 0 ? [] : GroupMenuItems
            .SelectMany(group => group.Child.Where(tool => MatchesMenu(group, keyword) || MatchesMenu(tool, keyword)))
            .ToArray();
        CandidateIndex = SearchResults.Length == 0 ? -1 : 0;
        OnPropertyChanged(nameof(ShowSearchResults));
        OnPropertyChanged(nameof(ShowNavigationGroups));
        VisibleToolCount = keyword.Length == 0 ? TotalToolCount : SearchResults.Length;
        SearchSummary = VisibleToolCount == 0
            ? "未找到匹配工具"
            : string.IsNullOrWhiteSpace(SearchKeyword)
                ? $"当前展示 {VisibleToolCount} 个工具"
                : $"已匹配 {VisibleToolCount} 个工具";
    }

    internal void MoveSearchCandidate(int delta)
    {
        // 回车或方向键可能先于防抖到达，应按输入框的最新关键词处理。
        ApplyMenuFilter();
        if (SearchResults.Length > 0)
        {
            CandidateIndex = Math.Clamp(CandidateIndex + delta, 0, SearchResults.Length - 1);
        }
    }

    internal bool OpenSearchCandidate(MenuBar? clicked = null)
    {
        ApplyMenuFilter();
        var menu = clicked is null
            ? SearchResults.ElementAtOrDefault(CandidateIndex)
            : SearchResults.FirstOrDefault(result => result.MenuType == clicked.MenuType);
        if (menu is null)
        {
            return false;
        }
        SelectMenu(menu);
        return true;
    }

    partial void OnSelectedListItemChanged(MenuBar? value)
    {
        SaveSessionInputs();
        OnPropertyChanged(nameof(IsHomeSelected));
        if (_currentSidebarItem is not null)
        {
            _currentSidebarItem.IsCurrent = false;
            _currentSidebarItem = null;
        }

        if (value?.MenuType is null)
        {
            return;
        }

        _currentSidebarItem = _toolMenuLookup.GetValueOrDefault(GetMenuKey(value));
        if (_currentSidebarItem is not null)
        {
            _currentSidebarItem.IsCurrent = true;
            var group = GroupMenuItems.FirstOrDefault(group => group.Child.Contains(_currentSidebarItem));
            if (group is not null)
            {
                group.IsExpanded = true;
            }
        }

        if (!_pageCache.TryGetValue(value.MenuType, out var page))
        {
            page = _serviceProvider.GetService(value.MenuType);
            if (page is null)
            {
                return;
            }

            _pageCache[value.MenuType] = page;
        }

        CurrentPage = page;
        UpdatePageHeader(value);
    }

    /// <summary>
    /// 恢复上次会话：主窗口打开后由视图层调用，按存档回到上次打开的工具页并还原侧栏折叠状态。
    /// 查不到存档或页面已不存在（改名/移除）时保持默认首页。
    /// </summary>
    public void RestoreLastSession()
    {
        try
        {
            var saved = _pageInputStore.TryLoad(PageId);
            if (saved.TryGetValue(nameof(IsSidebarCollapsed), out var collapsed))
            {
                IsSidebarCollapsed = PageInputValues.DecodeBool(collapsed, IsSidebarCollapsed);
            }

            if (saved.TryGetValue(nameof(SelectedListItem), out var menuKey)
                && !string.IsNullOrWhiteSpace(menuKey)
                && _toolMenuLookup.TryGetValue(menuKey, out var menu)
                && menu.MenuType != typeof(OverviewPageViewModel))
            {
                // 直接复用菜单注册表实例，触发与手动点击一致的导航链路
                SelectedListItem = menu;
            }
        }
        finally
        {
            // 恢复完成才放行存档提交：期间赋值触发的 OnChanged 不回写，之后由用户操作正常提交
            _sessionSaveEnabled = true;
        }
    }

    /// <summary>提交主窗口会话存档：记录侧栏折叠与当前选中页（MenuType 全名作稳定标识）。</summary>
    private void SaveSessionInputs()
    {
        if (!_sessionSaveEnabled)
        {
            return;
        }

        _pageInputStore.Save(PageId, new Dictionary<string, string?>
        {
            [nameof(IsSidebarCollapsed)] = PageInputValues.Encode(IsSidebarCollapsed),
            [nameof(SelectedListItem)] = SelectedListItem?.MenuType is null
                ? null
                : GetMenuKey(SelectedListItem),
        });
    }

    private IEnumerable<MenuBar> BuildCommonEntries(string keyword)
    {
        var addedKeys = new HashSet<string>(StringComparer.Ordinal);
        return GetRankedCommonMenus(keyword, addedKeys, MaxCommonEntryCount).ToList();
    }

    private IEnumerable<MenuBar> GetRankedCommonMenus(string keyword, HashSet<string> addedKeys, int maxCount)
    {
        foreach (var key in _toolUsageStatsService.GetTopToolKeys(_toolMenuLookup.Count))
        {
            if (!TryBuildCommonMenu(key, keyword, addedKeys, out var menu))
            {
                continue;
            }

            if (menu is null)
            {
                continue;
            }

            yield return menu;
            if (addedKeys.Count >= maxCount)
            {
                yield break;
            }
        }

        foreach (var defaultToolType in DefaultCommonToolTypes)
        {
            if (!TryBuildCommonMenu(GetMenuKey(defaultToolType), keyword, addedKeys, out var menu))
            {
                continue;
            }

            if (menu is null)
            {
                continue;
            }

            yield return menu;
            if (addedKeys.Count >= maxCount)
            {
                yield break;
            }
        }
    }

    private bool TryBuildCommonMenu(string key, string keyword, HashSet<string> addedKeys, out MenuBar? menu)
    {
        menu = null;

        if (string.IsNullOrWhiteSpace(key) || addedKeys.Contains(key))
        {
            return false;
        }

        if (!_toolMenuLookup.TryGetValue(key, out var source) || source.MenuType == typeof(OverviewPageViewModel))
        {
            return false;
        }

        if (!MatchesMenu(source, keyword))
        {
            return false;
        }

        addedKeys.Add(key);
        menu = CloneMenu(source);
        return true;
    }

    private void UpdatePageHeader(MenuBar menu)
    {
        CurrentPageTitle = menu.Title;

        if (menu.Title == "首页")
        {
            CurrentPageSubtitle = "开发工具总览，覆盖接口、编码、加密、格式化与系统辅助能力。";
            return;
        }

        var parent = _allGroupMenus.FirstOrDefault(group =>
            group.Child?.Any(child => child.Title == menu.Title && child.MenuType == menu.MenuType) == true);

        CurrentPageSubtitle = parent is null
            ? "当前工具页面。"
            : $"{parent.Title} · 直接可用的单页工具。";
    }

    private static bool MatchesMenu(MenuBar menu, string keyword)
    {
        return string.IsNullOrWhiteSpace(keyword)
               || menu.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase);
    }

    private static MenuBar CloneMenu(MenuBar source)
    {
        return new MenuBar
        {
            Title = source.Title,
            MenuType = source.MenuType,
            ToolTip = source.ToolTip,
            IconPath = source.IconPath
        };
    }

    private void OnGroupPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(MenuBar.IsExpanded) || sender is not MenuBar currentGroup || !currentGroup.IsExpanded)
        {
            return;
        }

        foreach (var group in GroupMenuItems)
        {
            if (ReferenceEquals(group, currentGroup) || !group.IsExpanded)
            {
                continue;
            }

            group.IsExpanded = false;
        }
    }

    private static string GetMenuKey(MenuBar menu)
    {
        return menu.MenuType?.FullName ?? menu.Title;
    }

    private static string GetMenuKey(Type menuType)
    {
        return menuType.FullName ?? menuType.Name;
    }

    private void OnActualThemeVariantChanged(object? sender, EventArgs e)
    {
        var app = Application.Current;
        if (app is null)
        {
            return;
        }

        if (app.RequestedThemeVariant is { } requestedVariant)
        {
            _themePreferenceService.SaveRequestedThemeVariant(requestedVariant);
        }
    }
}
