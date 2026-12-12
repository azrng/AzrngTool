using Avalonia.Styling;
using AzrngTools.Services;
using AzrngTools.Tests.TestDoubles;
using AzrngTools.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AzrngTools.Tests.ViewModels;

// 主窗口会话恢复回归：上次页面导航与侧栏折叠按存档还原，无存档时保持默认首页
public class MainWindowSessionRestoreTests
{
    [Theory]
    [InlineData("格式化", "JSON格式化")]
    [InlineData("JSON", "JSON格式化")]
    [InlineData(" json　格式 化 ", "JSON格式化")]
    [InlineData("API", "接口调试")]
    [InlineData("uuid", "GUID生成器")]
    [InlineData("HMAC HASH", "HMAC HASH")]
    [InlineData("文档工具", "PDF管理")]
    public void Search_PrioritizesToolsAndAliases_WithoutChangingPage(string keyword, string expected)
    {
        var vm = CreateViewModel(TestPageInputStores.Create());
        var initial = vm.SelectedListItem;
        vm.SearchKeyword = keyword;
        vm.MoveSearchCandidate(0);
        Assert.Equal(expected, vm.SearchResults.FirstOrDefault()?.Title);
        Assert.Equal(0, vm.CandidateIndex);
        Assert.Equal(vm.SearchResults.Length, vm.SearchResults.Distinct().Count());
        Assert.Same(initial, vm.SelectedListItem);
        Assert.True(vm.OpenSearchCandidate());
        Assert.Equal(expected, vm.SelectedListItem?.Title);
        Assert.Empty(vm.SearchResults);
    }

    [Fact]
    public void Search_ClearingWithNull_ReturnsToNavigation()
    {
        var vm = CreateViewModel(TestPageInputStores.Create());
        vm.SearchKeyword = "PDF";
        vm.MoveSearchCandidate(0);
        vm.SearchKeyword = null;
        Assert.True(vm.ShowNavigationGroups);
        Assert.Empty(vm.SearchResults);
    }

    [Fact]
    public void RestoreLastSession_WithArchive_NavigatesToLastPageAndRestoresSidebar()
    {
        var store = TestPageInputStores.Create();
        store.Save("main-window", new Dictionary<string, string?>
        {
            ["IsSidebarCollapsed"] = "true",
            ["SelectedListItem"] = "AzrngTools.ViewModels.Format.SqlFormatPageViewModel",
        });
        store.FlushPendingPagesForTests();

        var viewModel = CreateViewModel(store);
        viewModel.RestoreLastSession();

        Assert.True(viewModel.IsSidebarCollapsed);
        Assert.Equal(
            "AzrngTools.ViewModels.Format.SqlFormatPageViewModel",
            viewModel.SelectedListItem?.MenuType?.FullName);
    }

    [Fact]
    public void RestoreLastSession_WithoutArchive_StaysOnHomeAndEnablesSaving()
    {
        var store = TestPageInputStores.Create();

        var viewModel = CreateViewModel(store);
        viewModel.RestoreLastSession();

        Assert.False(viewModel.IsSidebarCollapsed);
        Assert.Equal(typeof(OverviewPageViewModel), viewModel.SelectedListItem?.MenuType);

        // 恢复完成后放行存档提交：切换页面应产生新的待写快照
        viewModel.ToggleSidebarCommand.Execute(null);
        store.FlushPendingPagesForTests();

        Assert.Equal("true", store.TryLoad("main-window")["IsSidebarCollapsed"]);
    }

    [Fact]
    public void RestoreLastSession_WithUnknownMenuKey_StaysOnHome()
    {
        var store = TestPageInputStores.Create();
        store.Save("main-window", new Dictionary<string, string?>
        {
            ["SelectedListItem"] = "AzrngTools.ViewModels.Gone.RemovedPageViewModel",
        });
        store.FlushPendingPagesForTests();

        var viewModel = CreateViewModel(store);
        viewModel.RestoreLastSession();

        // 存档里的页面已不存在（改名/移除），保持首页不导航
        Assert.Equal(typeof(OverviewPageViewModel), viewModel.SelectedListItem?.MenuType);
    }

    private static MainWindowViewModel CreateViewModel(IPageInputStoreService store)
    {
        // 页面解析用空容器：恢复断言只关心选中项与侧栏状态，不实际创建页面实例
        var serviceProvider = new ServiceCollection().BuildServiceProvider();
        return new MainWindowViewModel(
            serviceProvider,
            new TestToolUsageStatsService(),
            new TestThemePreferenceService(),
            store);
    }

    private sealed class TestToolUsageStatsService : IToolUsageStatsService
    {
        public void RecordToolUsage(string menuKey, string title)
        {
        }

        public IReadOnlyList<string> GetTopToolKeys(int maxCount)
        {
            return [];
        }
    }

    private sealed class TestThemePreferenceService : IThemePreferenceService
    {
        public ThemeVariant LoadRequestedThemeVariant()
        {
            return ThemeVariant.Default;
        }

        public void SaveRequestedThemeVariant(ThemeVariant themeVariant)
        {
        }
    }
}
