using Avalonia.Controls;
using AzrngTools.Utils.Events;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AzrngTools.ViewModels;

public partial class ViewModelBase : ObservableObject
{
    /// <summary>
    /// 获取应用主窗口的 TopLevel，无桌面宿主时返回 null
    /// </summary>
    protected static TopLevel? GetTopLevel()
    {
        return TopLevel.GetTopLevel(App.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.MainWindow
            : null);
    }

    /// <summary>
    /// 复制文本到剪贴板并经消息服务反馈结果：空内容、剪贴板不可用、复制异常均有对应提示
    /// </summary>
    protected static async Task CopyToClipboardAsync(IMessageService messageService, string? text, string successMessage, string emptyMessage)
    {
        // 用内置 IsNullOrWhiteSpace 而非扩展方法：编译器可据此收窄 string? 的空值流分析，避免下方传参告警
        if (string.IsNullOrWhiteSpace(text))
        {
            messageService.SendMessage(emptyMessage);
            return;
        }

        try
        {
            // SetTextAsync 回报真实写入结果：剪贴板不可用/被占用时不再提示"已复制"
            if (await ClipboardHelper.SetTextAsync(GetTopLevel(), text))
            {
                messageService.SendMessage(successMessage);
            }
            else
            {
                messageService.SendMessage("复制失败：剪贴板不可用");
            }
        }
        catch (Exception ex)
        {
            AppLog.LogError($"复制到剪贴板失败: {ex.Message}\n{ex.GetExceptionAndStack()}");
            messageService.SendMessage($"复制失败：{ex.Message}");
        }
    }
}
