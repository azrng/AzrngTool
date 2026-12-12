using System.Text.Json;
using System.Text.Json.Serialization;
using AzrngTools.Models.Network;

namespace AzrngTools.Services.Network;

public sealed partial class ApiRequestStoreService : IApiRequestStoreService, ISingletonDependency
{
    private const int MaxHistoryCount = 50;

    // 历史入库的请求/响应体截断上限：不截断时 50 条大响应会把历史文件撑到几十 MB，每次请求都全量读写
    private const int MaxStoredBodyLength = 64 * 1024;
    private readonly SemaphoreSlim _mutex = new(1, 1);
    private readonly string _filePath;

    public ApiRequestStoreService() : this(GetStoreFilePath())
    {
    }

    internal ApiRequestStoreService(string filePath) => _filePath = filePath;

    public async Task<IReadOnlyList<ApiRequestHistoryItem>> GetHistoryAsync(CancellationToken cancellationToken)
    {
        var store = await LoadStoreAsync(cancellationToken);
        return store.HistoryItems
            .OrderByDescending(item => item.Timestamp)
            .ToList();
    }

    public async Task<IReadOnlyList<ApiRequestHistoryItem>> AddHistoryAsync(ApiRequestSnapshot request, ApiResponseSnapshot? response, CancellationToken cancellationToken)
    {
        await _mutex.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreCoreAsync(cancellationToken);
            store.HistoryItems.Insert(0, CreateHistoryItem(request, response));

            if (store.HistoryItems.Count > MaxHistoryCount)
            {
                store.HistoryItems = store.HistoryItems.Take(MaxHistoryCount).ToList();
            }

            await SaveStoreCoreAsync(store, cancellationToken);
            return store.HistoryItems
                .OrderByDescending(item => item.Timestamp)
                .ToList();
        }
        finally
        {
            _mutex.Release();
        }
    }

    public async Task ClearHistoryAsync(CancellationToken cancellationToken)
    {
        await _mutex.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreCoreAsync(cancellationToken);
            store.HistoryItems.Clear();
            await SaveStoreCoreAsync(store, cancellationToken);
        }
        finally
        {
            _mutex.Release();
        }
    }

    public async Task DeleteHistoryAsync(string id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        await _mutex.WaitAsync(cancellationToken);
        try
        {
            var store = await LoadStoreCoreAsync(cancellationToken);
            store.HistoryItems.RemoveAll(item => item.Id == id);
            await SaveStoreCoreAsync(store, cancellationToken);
        }
        finally
        {
            _mutex.Release();
        }
    }

    private async Task<ApiRequestToolStore> LoadStoreAsync(CancellationToken cancellationToken)
    {
        await _mutex.WaitAsync(cancellationToken);
        try
        {
            return await LoadStoreCoreAsync(cancellationToken);
        }
        finally
        {
            _mutex.Release();
        }
    }

    private async Task<ApiRequestToolStore> LoadStoreCoreAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(_filePath))
            {
                return new ApiRequestToolStore();
            }

            var json = await File.ReadAllTextAsync(_filePath, cancellationToken);
            // 反序列化 50 条历史是 CPU 重活，移到线程池执行避免占用调用方（UI）线程
            var store = await Task.Run(() =>
                JsonSerializer.Deserialize(json, ApiRequestJsonContext.Default.ApiRequestToolStore) ?? new ApiRequestToolStore(), cancellationToken);
            var changed = false;
            foreach (var item in store.HistoryItems)
            {
                changed |= ProtectHistoryItem(item);
            }
            if (changed)
            {
                await SaveStoreCoreAsync(store, cancellationToken);
            }
            return store;
        }
        catch (JsonException ex)
        {
            AppLog.LogError($"加载接口调试历史记录失败: {ex.Message}\n{ex.GetExceptionAndStack()}");
            return new ApiRequestToolStore();
        }
    }

    private async Task SaveStoreCoreAsync(ApiRequestToolStore store, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_filePath);
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        Directory.CreateDirectory(directory);
        // 序列化 50 条历史同样是 CPU 重活，与读取侧一致移到线程池
        var json = await Task.Run(() => JsonSerializer.Serialize(store, ApiRequestJsonContext.Default.ApiRequestToolStore), cancellationToken);
        var tempFilePath = _filePath + ".tmp";
        await File.WriteAllTextAsync(tempFilePath, json, cancellationToken);
        File.Move(tempFilePath, _filePath, true);
    }

    // 历史与当前工作台的快照相互独立，脱敏或截断不能改变刚发出的请求及当前响应。
    private static ApiRequestHistoryItem CreateHistoryItem(ApiRequestSnapshot request, ApiResponseSnapshot? response)
    {
        var item = new ApiRequestHistoryItem
        {
            Id = Guid.NewGuid().ToString("N"),
            Timestamp = DateTime.UtcNow,
            Request = new ApiRequestSnapshot
            {
                Method = request.Method, Url = request.Url, BodyMode = request.BodyMode,
                BodyContent = request.BodyMode == ApiRequestBodyModes.None ? string.Empty : request.BodyContent,
                IgnoreSslErrors = request.IgnoreSslErrors, QueryParameters = request.QueryParameters.Select(CopyParameter).ToList(),
                FormFields = request.BodyMode is ApiRequestBodyModes.FormData or ApiRequestBodyModes.FormUrlEncoded
                    ? request.FormFields.Select(CopyParameter).ToList() : [],
                Headers = request.Headers.Select(CopyParameter).ToList()
            },
            Response = response is null ? null : new ApiResponseSnapshot
            {
                StatusCode = response.StatusCode, SizeBytes = response.SizeBytes, DurationMs = response.DurationMs,
                Content = response.Content, ErrorMessage = response.ErrorMessage, FinalUrl = response.FinalUrl,
                RequestSummary = response.RequestSummary,
                Headers = response.Headers.Select(h => new ApiResponseHeader { Name = h.Name, Value = h.Value }).ToList()
            }
        };
        ProtectHistoryItem(item);
        return item;
    }

    private static ApiRequestKeyValueItem CopyParameter(ApiRequestKeyValueItem row) =>
        new() { Name = row.Name, Value = row.Value, ValueOmitted = row.ValueOmitted };

    // 旧记录的截断提示位于第 65536 个字符之后，统一截取前缀即可移除旧提示并补上独立标记。
    private static bool ProtectHistoryItem(ApiRequestHistoryItem item)
    {
        var changed = false;
        var request = item.Request;
        foreach (var header in request.Headers)
        {
            if (IsCredentialHeader(header.Name) && !string.IsNullOrEmpty(header.Value))
            {
                header.Value = string.Empty;
                header.ValueOmitted = true;
                changed = true;
            }
        }
        if (request.BodyMode == ApiRequestBodyModes.None && (request.BodyContent.Length > 0 || item.RequestBodyTruncated))
        {
            // 旧版也保存过未启用的编辑框，空正文请求回放时无需补填这些内容。
            request.BodyContent = string.Empty;
            item.RequestBodyTruncated = false;
            changed = true;
        }
        else if (request.BodyContent.Length > MaxStoredBodyLength)
        {
            request.BodyContent = request.BodyContent[..MaxStoredBodyLength];
            request.FormFields.Clear();
            item.RequestBodyTruncated = true;
            changed = true;
        }
        if (item.Response is not { } response)
        {
            return changed;
        }
        foreach (var header in response.Headers)
        {
            if (IsCredentialHeader(header.Name) && header.Value != "[已隐去]")
            {
                header.Value = "[已隐去]";
                changed = true;
            }
        }
        if (response.Content.Length > MaxStoredBodyLength)
        {
            response.Content = response.Content[..MaxStoredBodyLength];
            item.ResponseBodyTruncated = true;
            changed = true;
        }
        return changed;
    }

    private static readonly HashSet<string> CredentialHeaders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Authorization", "Proxy-Authorization", "Cookie", "Set-Cookie", "X-Api-Key", "Api-Key", "X-Auth-Token"
    };

    private static bool IsCredentialHeader(string name) =>
        !string.IsNullOrWhiteSpace(name) && CredentialHeaders.Contains(name.Trim());

    private static string GetStoreFilePath()
    {
        var userDataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AzrngTools");
        return Path.Combine(userDataDirectory, "api-request-tool.json");
    }

    // 源生成 JSON 上下文：AOT 发布下不能用反射序列化
    [JsonSourceGenerationOptions(WriteIndented = true)]
    [JsonSerializable(typeof(ApiRequestToolStore))]
    private sealed partial class ApiRequestJsonContext : JsonSerializerContext
    {
    }
}
