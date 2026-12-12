using System.Text.Json;
using AzrngTools.Models.Network;
using AzrngTools.Services.Network;
using AzrngTools.Tests.TestDoubles;
using AzrngTools.ViewModels.Network;

namespace AzrngTools.Tests.Services.Network;

public class ApiRequestHistoryTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory().FullName;
    private string HistoryPath => Path.Combine(_directory, "history.json");

    [Fact]
    public async Task Store_ProtectsSensitiveHeadersAndBodiesWithoutChangingTheLiveResponse()
    {
        var store = new ApiRequestStoreService(HistoryPath);
        var request = CreateRequest();
        var response = new ApiResponseSnapshot
        {
            Headers = [new() { Name = "Set-Cookie", Value = "response-example" }],
            Content = new string('r', 65537)
        };
        var saved = Assert.Single(await store.AddHistoryAsync(request, response, default));
        var json = await File.ReadAllTextAsync(HistoryPath);
        Assert.DoesNotContain("request-example", json);
        Assert.DoesNotContain("response-example", json);
        Assert.True(saved.Request.Headers[0].ValueOmitted);
        Assert.True(saved.RequestBodyTruncated);
        Assert.True(saved.ResponseBodyTruncated);
        Assert.Equal(65536, saved.Request.BodyContent.Length);
        Assert.Equal("request-example", request.Headers[0].Value);
        Assert.Equal("response-example", response.Headers[0].Value);
        Assert.Equal(65537, response.Content.Length);
    }

    [Fact]
    public async Task LegacyHistory_IsProtectedOnReadAndRetainsItsIdentifier()
    {
        var request = CreateRequest();
        request.BodyContent = new string('x', 65536) + "\n\n--- 内容过大（原始 70000 字符），入库时已截断 ---";
        var legacy = new { HistoryItems = new[] { new { Id = "legacy", Request = request } } };
        await File.WriteAllTextAsync(HistoryPath, JsonSerializer.Serialize(legacy));
        var store = new ApiRequestStoreService(HistoryPath);
        var item = Assert.Single(await store.GetHistoryAsync(default));
        Assert.Equal("legacy", item.Id);
        Assert.True(item.RequestBodyTruncated);
        Assert.DoesNotContain("已截断", item.Request.BodyContent);
        Assert.DoesNotContain("request-example", await File.ReadAllTextAsync(HistoryPath));
        Assert.True(Assert.Single(await store.GetHistoryAsync(default)).Request.Headers[0].ValueOmitted);
    }

    [Fact]
    public async Task Replay_SupportsCompleteBodiesAtLimitAndRequiresRefillingOversizedForms()
    {
        var store = new ApiRequestStoreService(HistoryPath);
        var vm = new ApiRequestPageViewModel(new RecordingExecution(), store, new TestMessageService(), TestPageInputStores.Create());
        vm.RequestUrl = "https://example.invalid/";
        vm.SelectedBodyMode = ApiRequestBodyModes.RawText;
        vm.RequestBody = new string('x', 65536);
        await vm.SendRequestCommand.ExecuteAsync(null);
        vm.LoadHistoryItemCommand.Execute(Assert.Single(vm.HistoryItems));
        Assert.True(vm.SendRequestCommand.CanExecute(null));
        Assert.Equal(65536, vm.RequestBody.Length);

        vm.SelectedBodyMode = ApiRequestBodyModes.FormUrlEncoded;
        vm.FormFields.Add(new() { Name = "payload", Value = new string('x', 65536) });
        await vm.SendRequestCommand.ExecuteAsync(null);
        var form = vm.HistoryItems.Single(item => item.Request.BodyMode == ApiRequestBodyModes.FormUrlEncoded);
        Assert.Empty(form.Request.FormFields);
        vm.LoadHistoryItemCommand.Execute(form);
        Assert.False(vm.SendRequestCommand.CanExecute(null));
        vm.FormFields.Add(new() { Name = "payload", Value = "完整的表单值" });
        Assert.True(vm.SendRequestCommand.CanExecute(null));
    }

    [Fact]
    public async Task LoadedHistory_RequiresRefillingAndCanSkipOneSend()
    {
        var store = new ApiRequestStoreService(HistoryPath);
        var execution = new RecordingExecution();
        var vm = new ApiRequestPageViewModel(execution, store, new TestMessageService(), TestPageInputStores.Create());
        vm.RequestUrl = "https://example.invalid/";
        vm.SelectedBodyMode = ApiRequestBodyModes.RawText;
        vm.RequestBody = new string('x', 65537);
        vm.Headers.Add(new() { Name = "Authorization", Value = "request-example" });
        await vm.SendRequestCommand.ExecuteAsync(null);
        var item = Assert.Single(vm.HistoryItems);
        vm.LoadHistoryItemCommand.Execute(item);
        Assert.Empty(vm.RequestBody);
        Assert.False(vm.SendRequestCommand.CanExecute(null));
        await vm.SendRequestCommand.ExecuteAsync(null);
        Assert.Equal(1, execution.Count);

        vm.Headers[0].Value = "refilled";
        Assert.False(vm.SendRequestCommand.CanExecute(null));
        vm.RequestBody = "完整新正文";
        Assert.True(vm.SendRequestCommand.CanExecute(null));
        vm.SkipHistoryOnce = true;
        await vm.SendRequestCommand.ExecuteAsync(null);
        Assert.False(vm.SkipHistoryOnce);
        Assert.Single(await store.GetHistoryAsync(default));
        await vm.SendRequestCommand.ExecuteAsync(null);
        Assert.Equal(3, execution.Count);
        Assert.Equal(2, (await store.GetHistoryAsync(default)).Count);
        Assert.Equal("完整新正文", execution.LastRequest!.BodyContent);
    }

    private static ApiRequestSnapshot CreateRequest() => new()
    {
        Method = "POST", BodyMode = ApiRequestBodyModes.RawText, BodyContent = new string('x', 65537),
        Headers = [new() { Name = "aUtHoRiZaTiOn", Value = "request-example" }]
    };

    private sealed class RecordingExecution : IApiRequestExecutionService
    {
        public int Count { get; private set; }
        public ApiRequestSnapshot? LastRequest { get; private set; }

        public Task<ApiRequestExecutionResult> SendAsync(ApiRequestSnapshot request, CancellationToken cancellationToken)
        {
            Count++;
            LastRequest = request;
            return Task.FromResult(ApiRequestExecutionResult.Success(new ApiResponseSnapshot { StatusCode = 200 }));
        }
    }

    public void Dispose() => Directory.Delete(_directory, true);
}
