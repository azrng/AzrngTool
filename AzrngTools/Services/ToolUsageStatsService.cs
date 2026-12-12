using System.Text.Json;
using System.Text.Json.Serialization;
using Timer = System.Timers.Timer;

namespace AzrngTools.Services;

/// <summary>
/// 按工具使用频率推荐常用入口，并将统计数据持久化到用户目录。
/// 建议算法：
/// 1. 每次打开工具时累计 UseCount，并更新 LastUsedUtc。
/// 2. 频率分使用 log2(UseCount + 1) 做平滑，避免高频工具无限放大。
/// 3. 最近使用分使用 e^(-days / 7) 衰减，兼顾近期活跃度。
/// 4. 最终分数 = 频率分 * 0.75 + 最近分 * 0.25。
/// </summary>
public sealed partial class ToolUsageStatsService : IToolUsageStatsService, ISingletonDependency, IDisposable
{
    private const int DebounceIntervalMs = 2000;

    private readonly object _syncRoot = new();
    private readonly string _filePath;
    private readonly Timer _saveTimer;
    private bool _isDirty;
    private bool _disposed;
    private readonly ToolUsageStore _store;

    public ToolUsageStatsService()
        : this(GetStoreFilePath())
    {
        // 正常退出可能早于两秒防抖，最后一次用户操作也要保存。
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
    }

    /// <summary>测试钩子：指定存档文件路径，避免测试读写真实用户目录（与 PageInputStoreService 同模式）。</summary>
    internal ToolUsageStatsService(string filePath)
    {
        _filePath = filePath;
        _store = LoadStore();
        _saveTimer = new Timer(DebounceIntervalMs) { AutoReset = false };
        _saveTimer.Elapsed += (_, _) => FlushIfNeeded();
    }

    public void RecordToolUsage(string menuKey, string title)
    {
        if (string.IsNullOrWhiteSpace(menuKey))
        {
            return;
        }

        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }
            var now = DateTime.UtcNow;
            var record = _store.Records.FirstOrDefault(item => item.MenuKey == menuKey);
            if (record is null)
            {
                record = new ToolUsageRecord
                {
                    MenuKey = menuKey,
                    Title = title,
                    UseCount = 0
                };
                _store.Records.Add(record);
            }

            record.Title = title;
            record.UseCount += 1;
            record.LastUsedUtc = now;
            _isDirty = true;
            _saveTimer.Stop();
            _saveTimer.Start();
        }
    }

    private void OnProcessExit(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        lock (_syncRoot)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
            _saveTimer.Dispose();
        }
        FlushIfNeeded();
    }

    private void FlushIfNeeded()
    {
        lock (_syncRoot)
        {
            if (!_isDirty)
            {
                return;
            }

            try
            {
                SaveStore(_store);
                _isDirty = false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 保留待写标记，下一次工具切换或退出时重试。
                AppLog.LogError($"保存工具使用统计失败: {ex.Message}");
            }
        }
    }

    public IReadOnlyList<string> GetTopToolKeys(int maxCount)
    {
        if (maxCount <= 0)
        {
            return [];
        }

        lock (_syncRoot)
        {
            var now = DateTime.UtcNow;
            return _store.Records
                .Where(record => !string.IsNullOrWhiteSpace(record.MenuKey))
                .OrderByDescending(record => CalculateScore(record, now))
                .ThenByDescending(record => record.UseCount)
                .ThenByDescending(record => record.LastUsedUtc)
                .Take(maxCount)
                .Select(record => record.MenuKey)
                .ToList();
        }
    }

    private static double CalculateScore(ToolUsageRecord record, DateTime utcNow)
    {
        var safeUseCount = Math.Max(0, record.UseCount);
        var frequencyScore = Math.Log2(safeUseCount + 1);

        var lastUsedUtc = record.LastUsedUtc == default
            ? DateTime.MinValue
            : DateTime.SpecifyKind(record.LastUsedUtc, DateTimeKind.Utc);
        var daysSinceLastUse = Math.Max(0d, (utcNow - lastUsedUtc).TotalDays);
        var recencyScore = Math.Exp(-daysSinceLastUse / 7d);

        return frequencyScore * 0.75d + recencyScore * 0.25d;
    }

    private ToolUsageStore LoadStore()
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new ToolUsageStore();
            }

            var json = File.ReadAllText(_filePath);
            var store = JsonSerializer.Deserialize(json, ToolUsageStatsJsonContext.Default.ToolUsageStore);
            if (store?.Records is null)
            {
                return new ToolUsageStore();
            }
            store.Records.RemoveAll(record => record is null || string.IsNullOrWhiteSpace(record.MenuKey));
            return store;
        }
        catch (Exception ex)
        {
            AppLog.LogError($"加载工具使用统计失败: {ex.Message}\n{ex.GetExceptionAndStack()}");
            return new ToolUsageStore();
        }
    }

    private void SaveStore(ToolUsageStore store)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        Directory.CreateDirectory(directory);
        var json = JsonSerializer.Serialize(store, ToolUsageStatsJsonContext.Default.ToolUsageStore);
        var tempFilePath = _filePath + ".tmp";
        File.WriteAllText(tempFilePath, json);
        File.Move(tempFilePath, _filePath, true);
    }

    private static string GetStoreFilePath()
    {
        var userDataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AzrngTools");
        return Path.Combine(userDataDirectory, "tool-usage-stats.json");
    }

    // 源生成 JSON 上下文：AOT 发布下不能用反射序列化
    [JsonSourceGenerationOptions(WriteIndented = true)]
    [JsonSerializable(typeof(ToolUsageStore))]
    private sealed partial class ToolUsageStatsJsonContext : JsonSerializerContext
    {
    }
}
