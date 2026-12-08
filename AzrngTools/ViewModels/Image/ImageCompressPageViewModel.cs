using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;
using Azrng.Core.Results;
using AzrngTools.Models.Image;
using AzrngTools.Services.Image;
using AzrngTools.Utils.Events;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AzrngTools.ViewModels.Image;

/// <summary>
/// 图片无损压缩工作台：多选图片、批量无损压缩到各源目录 compressed 子目录、逐张与批量结果反馈。
/// </summary>
public partial class ImageCompressPageViewModel : ViewModelBase
{
    private readonly IMessageService _messageService;
    private readonly IImageCompressService _imageCompressService;

    public ImageCompressPageViewModel(
        IImageCompressService imageCompressService,
        IMessageService messageService)
    {
        _imageCompressService = imageCompressService;
        _messageService = messageService;
        StatusText = "请选择要压缩的图片（PNG）";
    }

    /// <summary>待压缩图片清单。</summary>
    public ObservableCollection<ImageFileRow> SelectedFiles { get; } = [];

    /// <summary>逐张压缩结果。</summary>
    public ObservableCollection<ImageCompressRow> Results { get; } = [];

    [ObservableProperty]
    private ImageFileRow? _selectedFile;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string _busyText = string.Empty;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private string _lastResultText = string.Empty;

    public bool HasFiles => SelectedFiles.Count > 0;

    public bool HasResults => Results.Count > 0;

    public bool HasLastResult => !string.IsNullOrWhiteSpace(LastResultText);

    public bool CanCompress => HasFiles && !IsBusy;

    public bool CanRemoveSelected => SelectedFile is not null && !IsBusy;

    /// <summary>空闲态可执行（添加 / 清空不依赖已选文件），供命令 CanExecute 绑定驱动按钮禁用。</summary>
    private bool CanExecuteWhileIdle() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanExecuteWhileIdle))]
    private async Task AddImagesAsync()
    {
        if (IsBusy)
        {
            return;
        }

        var topLevel = GetTopLevel();
        if (topLevel?.StorageProvider is null)
        {
            _messageService.SendMessage("无法打开文件选择器");
            return;
        }

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择图片",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("图片（PNG / JPEG）") { Patterns = ["*.png", "*.jpg", "*.jpeg"] },
                FilePickerFileTypes.All
            ]
        });

        if (files.Count == 0)
        {
            return;
        }

        var added = 0;
        foreach (var file in files)
        {
            var path = file.Path.LocalPath;
            if (string.IsNullOrWhiteSpace(path) || SelectedFiles.Any(row =>
                    string.Equals(row.FilePath, path, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            var size = TryGetFileSize(path);
            SelectedFiles.Add(new ImageFileRow(path, Path.GetFileName(path), FormatFileSize(size)));
            added++;
        }

        StatusText = added > 0
            ? $"已添加 {added} 张图片，共 {SelectedFiles.Count} 张待处理"
            : "所选图片均已在清单中";
        NotifyListChanged();
    }

    [RelayCommand(CanExecute = nameof(CanRemoveSelected))]
    private void RemoveSelected()
    {
        if (SelectedFile is null || IsBusy)
        {
            return;
        }

        SelectedFiles.Remove(SelectedFile);
        SelectedFile = null;
        StatusText = SelectedFiles.Count > 0
            ? $"已移除，共 {SelectedFiles.Count} 张待处理"
            : "请选择要压缩的图片（PNG）";
        NotifyListChanged();
    }

    [RelayCommand(CanExecute = nameof(CanCompress))]
    private async Task CompressAsync()
    {
        if (!CanCompress)
        {
            return;
        }

        var paths = SelectedFiles.Select(row => row.FilePath).ToList();
        await RunBusyAsync($"正在压缩 {paths.Count} 张图片...", async () =>
        {
            var result = await _imageCompressService.CompressBatchAsync(paths);

            // 失败时清空上一次结果；成功时按逐张条目重建结果列表。
            Results.Clear();
            if (result.IsSuccess && result.Data is not null)
            {
                foreach (var entry in result.Data.Entries)
                {
                    Results.Add(BuildRow(entry));
                }

                var message = result.Message ?? BuildSummary(result.Data);
                LastResultText = message;
                StatusText = message;
                _messageService.SendMessage(message);
            }
            else
            {
                ShowFailure(result.Message ?? "压缩失败");
            }

            OnPropertyChanged(nameof(HasResults));
        });
    }

    [RelayCommand(CanExecute = nameof(CanExecuteWhileIdle))]
    private void Clear()
    {
        if (IsBusy)
        {
            return;
        }

        SelectedFiles.Clear();
        Results.Clear();
        SelectedFile = null;
        LastResultText = string.Empty;
        StatusText = "请选择要压缩的图片（PNG）";
        NotifyListChanged();
    }

    private async Task RunBusyAsync(string busyText, Func<Task> action)
    {
        IsBusy = true;
        BusyText = busyText;
        StatusText = busyText;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            AppLog.LogError($"{busyText}失败: {ex.GetExceptionAndStack()}");
            ShowFailure($"{busyText}失败：{ex.Message}");
        }
        finally
        {
            IsBusy = false;
            BusyText = string.Empty;
        }
    }

    private void ShowFailure(string message)
    {
        LastResultText = message;
        StatusText = message;
        _messageService.SendMessage(message, "图片无损压缩");
    }

    private static ImageCompressRow BuildRow(ImageCompressEntry entry)
    {
        var statusText = entry.Status switch
        {
            ImageCompressStatus.Compressed => "已压缩",
            ImageCompressStatus.NoGain => "无收益",
            ImageCompressStatus.Skipped => "已跳过",
            _ => "失败",
        };

        var detail = entry.Status switch
        {
            ImageCompressStatus.Compressed =>
                $"{FormatFileSize(entry.OriginalBytes)} → {FormatFileSize(entry.CompressedBytes)}（{entry.Message}） → {entry.OutputFilePath}",
            _ => entry.Message,
        };

        return new ImageCompressRow(entry.FileName, statusText, detail, entry.Status);
    }

    private static string BuildSummary(ImageCompressBatchResult value)
    {
        return $"压缩完成：成功 {value.CompressedCount} 张，跳过 {value.SkippedCount} 张，失败 {value.FailedCount} 张，" +
               $"合计节省 {FormatFileSize(value.SavedBytes)}";
    }

    partial void OnSelectedFileChanged(ImageFileRow? value)
    {
        OnPropertyChanged(nameof(CanRemoveSelected));
        NotifyCommandStates();
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanCompress));
        OnPropertyChanged(nameof(CanRemoveSelected));
        NotifyCommandStates();
    }

    partial void OnLastResultTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasLastResult));
    }

    /// <summary>清单数量变化后刷新依赖 HasFiles 的派生属性与命令可用性。</summary>
    private void NotifyListChanged()
    {
        OnPropertyChanged(nameof(HasFiles));
        OnPropertyChanged(nameof(CanCompress));
        NotifyCommandStates();
    }

    private void NotifyCommandStates()
    {
        AddImagesCommand.NotifyCanExecuteChanged();
        RemoveSelectedCommand.NotifyCanExecuteChanged();
        CompressCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
    }

    private static long TryGetFileSize(string path)
    {
        try
        {
            return File.Exists(path) ? new FileInfo(path).Length : 0;
        }
        catch
        {
            return 0;
        }
    }

    private static string FormatFileSize(long bytes)
    {
        if (bytes < 1024)
        {
            return $"{bytes} B";
        }

        if (bytes < 1024 * 1024)
        {
            return $"{bytes / 1024d:F1} KB";
        }

        return $"{bytes / 1024d / 1024d:F1} MB";
    }

    private static TopLevel? GetTopLevel()
    {
        return TopLevel.GetTopLevel(App.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.MainWindow
            : null);
    }
}
