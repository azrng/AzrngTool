using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using AzrngTools.Models.Network;
using AzrngTools.Services;
using AzrngTools.Services.Network;
using AzrngTools.Utils;
using AzrngTools.Utils.Events;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzrngTools.ViewModels.Network;

public partial class ApiRequestPageViewModel : ViewModelBase
{
    private static readonly TimeZoneInfo ShanghaiTimeZone = ResolveShanghaiTimeZone();

    /// <summary>输入记忆存档的页面标识（DES-SETTINGS-002 接入清单）。</summary>
    private const string PageId = "network-api-request";

    private readonly IApiRequestExecutionService _executionService;
    private readonly IApiRequestStoreService _storeService;
    private readonly IMessageService _messageService;
    private readonly IPageInputStoreService _pageInputStore;
    private readonly object _requestLock = new();
    private readonly DebouncedActionDispatcher _historySearchDebouncer = new(TimeSpan.FromMilliseconds(200));
    private CancellationTokenSource? _requestCancellationTokenSource;
    private List<ApiRequestHistoryItemViewModel> _allHistoryItems = [];

    // 构造恢复期间的属性赋值会再次触发 OnXxxChanged，置位跳过保存提交避免恢复即回写
    private bool _isRestoring;
    private ApiRequestHistoryItemViewModel? _loadedHistory;
    private readonly List<ApiRequestParameterItemViewModel> _watchedReplayRows = [];

    public ApiRequestPageViewModel(
        IApiRequestExecutionService executionService,
        IApiRequestStoreService storeService,
        IMessageService messageService,
        IPageInputStoreService pageInputStore)
    {
        _executionService = executionService;
        _storeService = storeService;
        _messageService = messageService;
        _pageInputStore = pageInputStore;
        Headers.CollectionChanged += (_, _) => WatchReplayRows();
        FormFields.CollectionChanged += (_, _) => WatchReplayRows();

        HttpMethods =
        [
            "GET",
            "POST",
            "PUT",
            "DELETE",
            "PATCH",
            "HEAD",
            "OPTIONS"
        ];

        BodyModeOptions =
        [
            new ApiRequestBodyModeOptionViewModel { Mode = ApiRequestBodyModes.None, DisplayName = "不发送 Body" },
            new ApiRequestBodyModeOptionViewModel { Mode = ApiRequestBodyModes.RawJson, DisplayName = "JSON" },
            new ApiRequestBodyModeOptionViewModel { Mode = ApiRequestBodyModes.RawXml, DisplayName = "XML" },
            new ApiRequestBodyModeOptionViewModel { Mode = ApiRequestBodyModes.RawText, DisplayName = "Text" },
            new ApiRequestBodyModeOptionViewModel { Mode = ApiRequestBodyModes.FormUrlEncoded, DisplayName = "x-www-form-urlencoded" },
            new ApiRequestBodyModeOptionViewModel { Mode = ApiRequestBodyModes.FormData, DisplayName = "form-data" }
        ];

        // 默认选项赋值有防护：联动链 SelectedBodyModeOption→SelectedBodyMode 会在 _isRestoring 期外提交快照，
        // 默认值快照一旦入队，800ms 防抖后会覆盖上次会话存档（当前靠字段默认值相等侥幸不触发，显式防护杜绝）
        _isRestoring = true;
        SelectedBodyModeOption = BodyModeOptions[0];
        RestoreInputs();
        _isRestoring = false;
        _ = InitializeAsync();
    }

    public IReadOnlyList<string> HttpMethods { get; }

    public ObservableCollection<ApiRequestParameterItemViewModel> QueryParameters { get; } = [];

    public ObservableCollection<ApiRequestParameterItemViewModel> Headers { get; } = [];

    public ObservableCollection<ApiRequestParameterItemViewModel> FormFields { get; } = [];

    public ObservableCollection<ApiRequestHistoryItemViewModel> HistoryItems { get; } = [];

    public ObservableCollection<ApiRequestBodyModeOptionViewModel> BodyModeOptions { get; }

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isRequestInFlight;

    [ObservableProperty]
    private string _requestLoadingText = "正在发送请求...";

    [ObservableProperty]
    private string _statusMessage = "准备就绪。";

    [ObservableProperty]
    private string _selectedMethod = "GET";

    [ObservableProperty]
    private string _requestUrl = "https://";

    [ObservableProperty]
    private string _requestBody = string.Empty;

    [ObservableProperty]
    private bool _ignoreSslErrors;

    [ObservableProperty]
    private int _selectedConfigTabIndex;

    [ObservableProperty]
    private int _selectedResponseTabIndex;

    [ObservableProperty]
    private string _selectedBodyMode = ApiRequestBodyModes.None;

    [ObservableProperty]
    private ApiRequestBodyModeOptionViewModel? _selectedBodyModeOption;

    [ObservableProperty]
    private string _historySearchText = string.Empty;

    [ObservableProperty]
    private bool _isHistoryPaneOpen;

    [ObservableProperty]
    private bool _skipHistoryOnce;

    [ObservableProperty]
    private bool _hasHistoryItems;

    [ObservableProperty]
    private string _historySummaryText = "暂无历史记录。";

    [ObservableProperty]
    private bool _hasResponse;

    [ObservableProperty]
    private bool _showResponsePlaceholder = true;

    [ObservableProperty]
    private string _responseRequestUrlText = string.Empty;

    [ObservableProperty]
    private string _responseStatusText = string.Empty;

    [ObservableProperty]
    private bool _isResponseSuccess;

    [ObservableProperty]
    private bool _isResponseWarning;

    [ObservableProperty]
    private bool _isResponseError;

    [ObservableProperty]
    private string _responseDurationText = string.Empty;

    [ObservableProperty]
    private string _responseSizeText = string.Empty;

    [ObservableProperty]
    private string _responseBodyText = string.Empty;

    [ObservableProperty]
    private string _responseHeadersText = string.Empty;

    public bool IsFormBodyMode =>
        SelectedBodyMode == ApiRequestBodyModes.FormData || SelectedBodyMode == ApiRequestBodyModes.FormUrlEncoded;

    public bool HasRawBodyEditor =>
        SelectedBodyMode is ApiRequestBodyModes.RawJson or ApiRequestBodyModes.RawXml or ApiRequestBodyModes.RawText;

    public string HistoryPaneToggleText => IsHistoryPaneOpen ? "收起历史" : "历史侧栏";

    public bool ShowHistoryEmptyPlaceholder => !HasHistoryItems;

    public string ReplayHint
    {
        get
        {
            if (_loadedHistory is null)
            {
                return string.Empty;
            }
            var omittedHeaders = _loadedHistory.Request.Headers.Where(header => header.ValueOmitted)
                .GroupBy(header => header.Name.Trim(), StringComparer.OrdinalIgnoreCase);
            foreach (var omitted in omittedHeaders)
            {
                var filledCount = Headers.Count(header => string.Equals(header.Name.Trim(), omitted.Key, StringComparison.OrdinalIgnoreCase)
                                                          && !string.IsNullOrWhiteSpace(header.Value));
                if (filledCount < omitted.Count())
                {
                    return $"请在 Headers 中补填 {omitted.Key}。";
                }
            }
            if (_loadedHistory.RequestBodyTruncated)
            {
                var filled = IsFormBodyMode ? FormFields.Any(row => !string.IsNullOrWhiteSpace(row.Name))
                    : HasRawBodyEditor && !string.IsNullOrWhiteSpace(RequestBody);
                if (!filled)
                {
                    return "历史正文已截断，请在 Body 中重新填写完整内容。";
                }
            }
            return string.Empty;
        }
    }

    public bool HasReplayHint => ReplayHint.Length > 0;

    private void WatchReplayRows()
    {
        foreach (var row in _watchedReplayRows)
        {
            row.PropertyChanged -= OnReplayRowChanged;
        }
        _watchedReplayRows.Clear();
        if (_loadedHistory is not null)
        {
            _watchedReplayRows.AddRange(Headers.Concat(FormFields));
            foreach (var row in _watchedReplayRows)
            {
                row.PropertyChanged += OnReplayRowChanged;
            }
        }
        UpdateReplayState();
    }

    private void OnReplayRowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => UpdateReplayState();

    private void UpdateReplayState()
    {
        OnPropertyChanged(nameof(ReplayHint));
        OnPropertyChanged(nameof(HasReplayHint));
        SendRequestCommand.NotifyCanExecuteChanged();
    }

    partial void OnRequestBodyChanged(string value) => UpdateReplayState();

    public bool ShowResponsePlaceholderCard => ShowResponsePlaceholder && !IsRequestInFlight;

    public string RequestBodyPlaceholder => SelectedBodyMode switch
    {
        ApiRequestBodyModes.RawJson => "输入 JSON 请求体",
        ApiRequestBodyModes.RawXml => "输入 XML 请求体",
        ApiRequestBodyModes.RawText => "输入纯文本请求体",
        _ => "当前 Body 模式不需要原始文本。"
    };

    private async Task InitializeAsync()
    {
        try
        {
            IsBusy = true;
            await RefreshHistoryAsync();
            StatusMessage = "接口工作台已就绪。";
        }
        catch (Exception exception)
        {
            AppLog.LogError($"接口调试工作台初始化失败: {exception.Message}\n{exception.GetExceptionAndStack()}");
            StatusMessage = $"初始化失败：{exception.Message}";
            _messageService.SendMessage(StatusMessage);
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnSelectedBodyModeOptionChanged(ApiRequestBodyModeOptionViewModel? value)
    {
        if (value is not null && SelectedBodyMode != value.Mode)
        {
            SelectedBodyMode = value.Mode;
        }
    }

    partial void OnSelectedBodyModeChanged(string value)
    {
        // 恢复期间保留下方选项联动，仅跳过保存提交避免恢复即回写
        if (!_isRestoring)
        {
            SaveInputs();
        }

        OnPropertyChanged(nameof(IsFormBodyMode));
        OnPropertyChanged(nameof(HasRawBodyEditor));
        OnPropertyChanged(nameof(RequestBodyPlaceholder));
        UpdateReplayState();

        var match = BodyModeOptions.FirstOrDefault(item => item.Mode == value);
        if (match is not null && !ReferenceEquals(match, SelectedBodyModeOption))
        {
            SelectedBodyModeOption = match;
        }
    }

    partial void OnRequestUrlChanged(string value)
    {
        if (_isRestoring)
        {
            return;
        }

        SaveInputs();
    }

    partial void OnSelectedMethodChanged(string value)
    {
        if (_isRestoring)
        {
            return;
        }

        SaveInputs();
    }

    partial void OnIgnoreSslErrorsChanged(bool value)
    {
        if (_isRestoring)
        {
            return;
        }

        SaveInputs();
    }

    partial void OnSelectedConfigTabIndexChanged(int value)
    {
        if (_isRestoring)
        {
            return;
        }

        SaveInputs();
    }

    // 只保存请求配置输入；请求体、参数集合键值与历史记录相关状态不入存档
    private void SaveInputs()
    {
        _pageInputStore.Save(PageId, new Dictionary<string, string?>
        {
            [nameof(RequestUrl)] = PageInputValues.Encode(RequestUrl),
            [nameof(SelectedMethod)] = PageInputValues.Encode(SelectedMethod),
            [nameof(SelectedBodyMode)] = PageInputValues.Encode(SelectedBodyMode),
            [nameof(IgnoreSslErrors)] = PageInputValues.Encode(IgnoreSslErrors),
            [nameof(SelectedConfigTabIndex)] = PageInputValues.Encode(SelectedConfigTabIndex),
        });
    }

    private void RestoreInputs()
    {
        var saved = _pageInputStore.TryLoad(PageId);
        if (saved.Count == 0)
        {
            return;
        }

        _isRestoring = true;
        try
        {
            if (saved.TryGetValue(nameof(RequestUrl), out var requestUrl) && requestUrl is not null)
            {
                RequestUrl = requestUrl;
            }

            if (saved.TryGetValue(nameof(SelectedMethod), out var selectedMethod) && selectedMethod is not null)
            {
                SelectedMethod = selectedMethod;
            }

            if (saved.TryGetValue(nameof(SelectedBodyMode), out var selectedBodyMode) && selectedBodyMode is not null)
            {
                SelectedBodyMode = selectedBodyMode;
            }

            if (saved.TryGetValue(nameof(IgnoreSslErrors), out var ignoreSslErrors))
            {
                IgnoreSslErrors = PageInputValues.DecodeBool(ignoreSslErrors, IgnoreSslErrors);
            }

            if (saved.TryGetValue(nameof(SelectedConfigTabIndex), out var selectedConfigTabIndex))
            {
                SelectedConfigTabIndex = PageInputValues.DecodeInt32(selectedConfigTabIndex, SelectedConfigTabIndex);
            }
        }
        finally
        {
            _isRestoring = false;
        }
    }

    partial void OnHistorySearchTextChanged(string value)
    {
        // 历史卡片视觉节点多，逐键全量重建可感卡顿，加 200ms 防抖
        _historySearchDebouncer.Debounce(ApplyHistoryFilter);
    }

    partial void OnIsHistoryPaneOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(HistoryPaneToggleText));
    }

    partial void OnHasHistoryItemsChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowHistoryEmptyPlaceholder));
    }

    partial void OnIsRequestInFlightChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowResponsePlaceholderCard));
        SendRequestCommand.NotifyCanExecuteChanged();
    }

    partial void OnShowResponsePlaceholderChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowResponsePlaceholderCard));
    }

    private bool CanSendRequest() => !IsRequestInFlight && !HasReplayHint;

    [RelayCommand(CanExecute = nameof(CanSendRequest))]
    private async Task SendRequestAsync()
    {
        if (!CanSendRequest())
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(RequestUrl))
        {
            StatusMessage = "请求地址不能为空。";
            _messageService.SendMessage(StatusMessage);
            return;
        }

        var snapshot = BuildRequestSnapshot();
        var recordHistory = !SkipHistoryOnce;
        SkipHistoryOnce = false;
        var cancellationTokenSource = new CancellationTokenSource();
        lock (_requestLock)
        {
            _requestCancellationTokenSource?.Dispose();
            _requestCancellationTokenSource = cancellationTokenSource;
        }

        try
        {
            IsRequestInFlight = true;
            RequestLoadingText = $"正在发送 {snapshot.Method} 请求...";
            StatusMessage = RequestLoadingText;

            var result = await _executionService.SendAsync(snapshot, cancellationTokenSource.Token);
            ApplyResponse(result.Response, result.IsSuccess);
            StatusMessage = result.Message;

            if (!result.IsCanceled && recordHistory)
            {
                try
                {
                    var history = await _storeService.AddHistoryAsync(snapshot, result.Response, CancellationToken.None);
                    _allHistoryItems = history.Select(ToHistoryItemViewModel).ToList();
                    ApplyHistoryFilter();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    StatusMessage = $"{result.Message} 历史记录写入失败。";
                    _messageService.SendMessage(StatusMessage);
                }
            }

            if (!result.IsSuccess && !result.IsCanceled)
            {
                _messageService.SendMessage(result.Message);
            }
        }
        finally
        {
            IsRequestInFlight = false;

            lock (_requestLock)
            {
                if (ReferenceEquals(_requestCancellationTokenSource, cancellationTokenSource))
                {
                    _requestCancellationTokenSource = null;
                }
            }

            cancellationTokenSource.Dispose();
        }
    }

    [RelayCommand]
    private void CancelRequest()
    {
        CancellationTokenSource? cancellationTokenSource;
        lock (_requestLock)
        {
            cancellationTokenSource = _requestCancellationTokenSource;
        }

        if (cancellationTokenSource is null || cancellationTokenSource.IsCancellationRequested)
        {
            return;
        }

        RequestLoadingText = "正在取消请求...";
        StatusMessage = RequestLoadingText;
        try
        {
            cancellationTokenSource.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 请求恰好在取引用与取消之间完成，CTS 已在发送流程的 finally 中释放，此时无需再取消
        }
    }

    [RelayCommand]
    private void ToggleHistoryPane()
    {
        if (IsRequestInFlight)
        {
            return;
        }

        IsHistoryPaneOpen = !IsHistoryPaneOpen;
    }

    [RelayCommand]
    private async Task ClearHistoryAsync()
    {
        await _storeService.ClearHistoryAsync(CancellationToken.None);
        await RefreshHistoryAsync();
        StatusMessage = "请求历史已清空。";
    }

    [RelayCommand]
    private async Task DeleteHistoryItemAsync(ApiRequestHistoryItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        await _storeService.DeleteHistoryAsync(item.Id, CancellationToken.None);
        await RefreshHistoryAsync();
        StatusMessage = "已删除所选历史记录。";
    }

    [RelayCommand]
    private void LoadHistoryItem(ApiRequestHistoryItemViewModel? item)
    {
        if (item is null || IsRequestInFlight)
        {
            return;
        }

        _loadedHistory = null;
        SelectedMethod = item.Request.Method;
        RequestUrl = item.Request.Url;
        ApplySnapshot(item.Request, item.RequestBodyTruncated);
        if (item.RequestBodyTruncated || item.Request.Headers.Any(h => h.ValueOmitted))
        {
            _loadedHistory = item;
        }
        WatchReplayRows();
        ApplyResponse(item.Response, item.Response?.StatusCode is not null && string.IsNullOrWhiteSpace(item.Response.ErrorMessage));
        if (item.ResponseBodyTruncated)
        {
            ResponseBodyText += "\n\n（历史响应只保留了前 65536 个字符）";
        }
        IsHistoryPaneOpen = false;
        StatusMessage = $"已载入 {item.Timestamp.ToLocalTime():yyyy-MM-dd HH:mm} 的请求记录。";
    }

    [RelayCommand]
    private void AddQueryParameter()
    {
        QueryParameters.Add(new ApiRequestParameterItemViewModel());
    }

    [RelayCommand]
    private void AddHeader()
    {
        Headers.Add(new ApiRequestParameterItemViewModel());
    }

    [RelayCommand]
    private void AddFormField()
    {
        FormFields.Add(new ApiRequestParameterItemViewModel());
    }

    [RelayCommand]
    private void RemoveParameter(ApiRequestParameterItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        QueryParameters.Remove(item);
        Headers.Remove(item);
        FormFields.Remove(item);
    }

    [RelayCommand]
    private void ClearCurrentRequest()
    {
        if (IsRequestInFlight)
        {
            return;
        }

        _loadedHistory = null;
        WatchReplayRows();
        SkipHistoryOnce = false;
        SelectedMethod = "GET";
        RequestUrl = "https://";
        RequestBody = string.Empty;
        IgnoreSslErrors = false;
        SelectedBodyMode = ApiRequestBodyModes.None;

        QueryParameters.Clear();
        Headers.Clear();
        FormFields.Clear();

        ResetResponse();
        StatusMessage = "当前请求配置已清空。";
    }

    [RelayCommand]
    private Task CopyResponseBodyAsync() =>
        CopyToClipboardAsync(_messageService, ResponseBodyText, "响应体已复制到剪贴板。", "当前没有可复制的响应体内容。");

    [RelayCommand]
    private Task CopyResponseHeadersAsync() =>
        CopyToClipboardAsync(_messageService, ResponseHeadersText, "响应头已复制到剪贴板。", "当前没有可复制的响应头内容。");

    private ApiRequestSnapshot BuildRequestSnapshot()
    {
        var snapshot = new ApiRequestSnapshot
        {
            Method = SelectedMethod,
            Url = RequestUrl,
            BodyMode = SelectedBodyMode,
            BodyContent = RequestBody,
            IgnoreSslErrors = IgnoreSslErrors,
            QueryParameters = QueryParameters.Select(ToKeyValue).ToList(),
            Headers = Headers.Select(ToKeyValue).ToList(),
            FormFields = FormFields.Select(ToKeyValue).ToList()
        };

        if (snapshot.BodyMode is ApiRequestBodyModes.FormData or ApiRequestBodyModes.FormUrlEncoded)
        {
            snapshot.BodyContent = SerializeFormFields(snapshot.FormFields);
        }

        return snapshot;
    }

    private void ApplySnapshot(ApiRequestSnapshot snapshot, bool bodyTruncated)
    {
        RequestBody = bodyTruncated ? string.Empty : snapshot.BodyContent;
        IgnoreSslErrors = snapshot.IgnoreSslErrors;
        SelectedBodyMode = snapshot.BodyMode;

        ResetCollection(QueryParameters, snapshot.QueryParameters.Select(ToViewModel));
        ResetCollection(Headers, snapshot.Headers.Select(ToViewModel));

        var formFields = !bodyTruncated && IsFormBodyMode && snapshot.FormFields.Count == 0
            ? ApiRequestExecutionService.ParseKeyValuePairs(snapshot.BodyContent)
            : snapshot.FormFields;
        ResetCollection(FormFields, formFields.Select(ToViewModel));

        if (SelectedBodyMode is ApiRequestBodyModes.FormData or ApiRequestBodyModes.FormUrlEncoded)
        {
            RequestBody = string.Empty;
        }
    }

    private void ApplyResponse(ApiResponseSnapshot? response, bool success)
    {
        if (response is null)
        {
            ResetResponse();
            return;
        }

        HasResponse = true;
        ShowResponsePlaceholder = false;
        ResponseRequestUrlText = response.FinalUrl;
        IsResponseSuccess = success && response.StatusCode is >= 200 and < 300;
        IsResponseWarning = success && response.StatusCode is >= 300 and < 400;
        IsResponseError = !IsResponseSuccess && !IsResponseWarning;
        ResponseStatusText = success && response.StatusCode is { } code
            ? $"HTTP {code}"
            : "请求失败";
        ResponseDurationText = response.DurationMs > 0 ? $"{response.DurationMs} ms" : "未返回耗时";
        ResponseSizeText = response.SizeBytes > 0 ? FormatBytes(response.SizeBytes) : "0 B";
        ResponseBodyText = BuildResponseBodyDisplayText(response.Content);
        ResponseHeadersText = response.Headers.Count > 0
            ? string.Join(Environment.NewLine, response.Headers.Select(item => $"{item.Name}: {item.Value}"))
            : "未返回响应头。";
    }

    private void ResetResponse()
    {
        HasResponse = false;
        ShowResponsePlaceholder = true;
        ResponseRequestUrlText = string.Empty;
        ResponseStatusText = string.Empty;
        IsResponseSuccess = false;
        IsResponseWarning = false;
        IsResponseError = false;
        ResponseDurationText = string.Empty;
        ResponseSizeText = string.Empty;
        ResponseBodyText = string.Empty;
        ResponseHeadersText = string.Empty;
    }

    private async Task RefreshHistoryAsync()
    {
        var history = await _storeService.GetHistoryAsync(CancellationToken.None);
        _allHistoryItems = history.Select(ToHistoryItemViewModel).ToList();
        ApplyHistoryFilter();
    }

    private void ApplyHistoryFilter()
    {
        var keyword = HistorySearchText?.Trim();
        var filtered = string.IsNullOrWhiteSpace(keyword)
            ? _allHistoryItems
            : _allHistoryItems.Where(item =>
                    item.Method.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                    || item.Url.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                    || item.StatusText.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                .ToList();

        ResetCollection(HistoryItems, filtered);
        HasHistoryItems = filtered.Count > 0;

        HistorySummaryText = _allHistoryItems.Count switch
        {
            0 => "暂无历史记录。",
            _ when filtered.Count == _allHistoryItems.Count => $"共 {_allHistoryItems.Count} 条历史记录。",
            _ => $"筛选结果 {filtered.Count} / {_allHistoryItems.Count}。"
        };

        if (!HasHistoryItems)
        {
            IsHistoryPaneOpen = false;
        }
    }

    private static ApiRequestKeyValueItem ToKeyValue(ApiRequestParameterItemViewModel item)
    {
        return new ApiRequestKeyValueItem
        {
            Name = item.Name,
            Value = item.Value
        };
    }

    private static ApiRequestParameterItemViewModel ToViewModel(ApiRequestKeyValueItem item)
    {
        return new ApiRequestParameterItemViewModel
        {
            Name = item.Name,
            Value = item.Value
        };
    }

    private static ApiRequestHistoryItemViewModel ToHistoryItemViewModel(ApiRequestHistoryItem item)
    {
        var response = item.Response;
        var statusText = response?.StatusCode is { } statusCode
            ? statusCode.ToString()
            : string.IsNullOrWhiteSpace(response?.ErrorMessage)
                ? "-"
                : "失败";

        return new ApiRequestHistoryItemViewModel
        {
            Id = item.Id,
            Method = item.Request.Method,
            Url = item.Request.Url,
            Timestamp = item.Timestamp,
            TimestampText = FormatShanghaiTime(item.Timestamp),
            Request = item.Request,
            Response = response,
            RequestBodyTruncated = item.RequestBodyTruncated,
            ResponseBodyTruncated = item.ResponseBodyTruncated,
            StatusText = statusText,
            DurationText = response?.DurationMs > 0 ? $"{response.DurationMs} ms" : "-",
            SizeText = response?.SizeBytes > 0 ? FormatBytes(response.SizeBytes) : "-"
        };
    }

    private static void ResetCollection<T>(ObservableCollection<T> target, IEnumerable<T> items)
    {
        target.Clear();
        foreach (var item in items)
        {
            target.Add(item);
        }
    }

    private static string SerializeFormFields(IEnumerable<ApiRequestKeyValueItem> fields)
    {
        return string.Join("&", fields
            .Where(item => !string.IsNullOrWhiteSpace(item.Name))
            .Select(item => $"{Uri.EscapeDataString(item.Name)}={Uri.EscapeDataString(item.Value)}"));
    }

    // 响应体展示上限：超大文本在 Wrap 模式 TextBox 里构建文本布局会冻结 UI，超出部分截断展示
    private const int MaxResponseBodyDisplayLength = 1024 * 1024;

    private static string BuildResponseBodyDisplayText(string content)
    {
        if (content.Length <= MaxResponseBodyDisplayLength)
        {
            return content;
        }

        return string.Concat(
            content.AsSpan(0, MaxResponseBodyDisplayLength),
            $"\n\n--- 响应体过大（原始 {content.Length} 字符），已截断展示 ---");
    }

    private static string FormatBytes(long sizeBytes)
    {
        var units = new[] { "B", "KB", "MB", "GB" };
        double current = sizeBytes;
        var index = 0;

        while (current >= 1024 && index < units.Length - 1)
        {
            current /= 1024;
            index++;
        }

        return $"{current:0.##} {units[index]}";
    }

    private static string FormatShanghaiTime(DateTime timestamp)
    {
        var normalizedTimestamp = timestamp.Kind switch
        {
            DateTimeKind.Unspecified => DateTime.SpecifyKind(timestamp, DateTimeKind.Utc),
            _ => timestamp
        };

        var shanghaiTime = TimeZoneInfo.ConvertTime(normalizedTimestamp, ShanghaiTimeZone);
        return shanghaiTime.ToString("HH:mm");
    }

    private static TimeZoneInfo ResolveShanghaiTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("China Standard Time");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Shanghai");
        }
    }
}
