using AzrngTools.Services;

namespace AzrngTools.Tests.Services;

public class ToolUsageStatsTests
{
    [Fact]
    public void CloseBeforeDebounce_PersistsRankingForNextSession()
    {
        var directory = Directory.CreateTempSubdirectory("AzrngTools-usage-");
        try
        {
            var file = Path.Combine(directory.FullName, "stats.json");
            using (var stats = new ToolUsageStatsService(file))
            {
                stats.RecordToolUsage("pdf", "PDF管理");
                stats.RecordToolUsage("pdf", "PDF管理");
                stats.RecordToolUsage("api", "接口调试");
            }

            using var restored = new ToolUsageStatsService(file);
            Assert.Equal(new[] { "pdf", "api" }, restored.GetTopToolKeys(3));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
