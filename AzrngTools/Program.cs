using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia.Threading;
#if DEBUG
using Keincheck.Avalonia;
#endif
using AzrngTools.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AzrngTools;

internal sealed class Program
{
    /// <summary>
    /// 启动耗时锚点：Main 入口 → 主窗口首次打开，由 MainWindow.OnWindowOpened 结算并写性能日志
    /// （T026 关 R2R 后启动变慢，需要实机数据跟踪）。
    /// 必须配合 Main 首行的 RuntimeHelpers.RunClassConstructor 使用：本类型只有字段初始化器，
    /// 编译器标为 beforefieldinit，CLR 允许把静态初始化推迟到首次静态成员访问——而 Main 不触碰本字段，
    /// 首次访问发生在 OnWindowOpened 内，导致计时器与结算同时发生、耗时恒记 0ms（T051 修）。
    /// </summary>
    internal static readonly Stopwatch StartupStopwatch = Stopwatch.StartNew();

    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args)
    {
        // 显式触发静态初始化，把 StartupStopwatch 锚点钉在 Main 入口，此后计时才有意义
        RuntimeHelpers.RunClassConstructor(typeof(Program).TypeHandle);

        RegisterAppDomainExceptionHandler();
        RegisterUnobservedTaskExceptionHandler();

        // PdfSharp 6.5.0 起许可证为 AGPL-3.0-only：构造任何 PdfDocument 前必须显式接受，
        // 否则 PDF 管理页上传/分割在运行时抛 PdfSharpLicenseException（AGPL 义务已经用户确认接受）
        PdfSharp.PdfSharpLicense.SetAgplLicense();

        try
        {
            BuildAvaloniaApp()
                .StartWithClassicDesktopLifetime(args);
            TryApplyPreparedUpdateOnExit();
        }
        catch (Exception ex)
        {
            AppLog.WriteMyLogs("启动异常", ex.GetExceptionAndStack());
            throw;
        }
    }

    /// <summary>
    /// 退出时静默应用已就绪的更新包（只替换文件不重启），下次启动即为新版本；
    /// 手动“立即更新”已发起过替换时由 coordinator 内部标记跳过。
    /// </summary>
    private static void TryApplyPreparedUpdateOnExit()
    {
        try
        {
            var app = App.Current;
            if (app is null)
            {
                return;
            }

            var coordinator = app.Services.GetService<IAppUpdateCoordinatorService>();
            if (coordinator is null)
            {
                return;
            }

            // UI 调度器已停转，放线程池执行避免异步续延死锁；限时等待，超时放弃本轮（缓存包下次启动仍会重试）
            Task.Run(coordinator.TryApplyPreparedUpdateOnExit).Wait(TimeSpan.FromSeconds(10));
        }
        catch (Exception ex)
        {
            AppLog.WriteMyLogs("退出时应用更新", ex.GetExceptionAndStack());
        }
    }

    private static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace()
#if DEBUG
            .UseMcpClient(options =>
            {
                options.AppId = "AzrngTools";
                options.Log = message => Trace.WriteLine($"[keincheck] {message}");
            });
#else
            ;
#endif

    internal static void RegisterUiThreadExceptionHandler()
    {
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            e.Handled = true;
            AppLog.WriteMyLogs("UI线程未处理异常", e.Exception.GetExceptionAndStack());
        };
    }

    private static void RegisterAppDomainExceptionHandler()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is not Exception exception)
            {
                return;
            }

            AppLog.WriteMyLogs("未处理异常", exception.GetExceptionAndStack());
        };
    }

    // 未观察的任务异常只在 GC 终结时浮出，默认静默丢失；标记已观察并留痕，用于发现被遗忘的后台任务错误
    private static void RegisterUnobservedTaskExceptionHandler()
    {
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            e.SetObserved();
            AppLog.WriteMyLogs("未观察任务异常", e.Exception.GetExceptionAndStack());
        };
    }
}
