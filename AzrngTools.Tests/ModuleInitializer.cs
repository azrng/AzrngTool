using AzrngTools.Utils;
using System.IO;
using System.Runtime.CompilerServices;

namespace AzrngTools.Tests;

/// <summary>
/// 测试进程统一装配：
/// 1. PdfSharp 6.5.0 起 AGPL 授权必须在构造任何 PdfDocument 前显式接受——统一在此调用
///    （原散点补调遗漏 PerformanceProbeTests.CreateSamplePdf，PDF 拆分探针长期抛 PdfSharpLicenseException
///    从未产出计时数据，T051 修）；SetAgplLicense 幂等，Program.Main 与个别用例的重复调用不受影响。
/// 2. AppLog 日志目录重定向到临时区：未显式 ConfigureForTests 的用例
///    （页面输入/主题服务错误路径、性能探针等）不再向真实 %LOCALAPPDATA%\AzrngTools\logs 写日志。
///    AppLogTests 自己的用例会再次调用 ConfigureForTests 指向各自目录，该钩子幂等可覆盖。
/// </summary>
internal static class TestModuleInitializer
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        PdfSharp.PdfSharpLicense.SetAgplLicense();
        AppLog.ConfigureForTests(Path.Combine(Path.GetTempPath(), "AzrngTools.Tests", "logs"));
    }
}
