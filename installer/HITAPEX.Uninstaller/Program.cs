using System.Globalization;
using System.Runtime.InteropServices;
using Installer.Core;

namespace HITAPEX.Uninstaller;

/// <summary>
/// 轻量化卸载器入口（NativeAOT 原生单文件）：
///   - 正常启动：自绘 Win32 确认窗 → UninstallerCore.Run → 自绘结果窗（无 WPF 依赖）
///   - --drop-self：由 %TEMP% 副本启动的自删除模式（无 UI），删除原卸载器与安装目录
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // 启动标记 + 全局兜底：任何异常写入日志并在屏幕上提示，避免"无窗口静默退出"
        WriteLog($"main: started ({BuildTag})");
        SelfRemoval.LogSink = WriteLog;
        try
        {
            // 保险：手动初始化 COM 单线程套间（AOT 下对 [STAThread] 的处理按系统而定）
            try
            {
                _ = CoInitializeEx(IntPtr.Zero, 0 /*COINIT_APARTMENTTHREADED*/);
            }
            catch (Exception ex)
            {
                WriteLog($"main: CoInitializeEx failed: {ex.Message}");
            }

            // 自删除副本模式（由 %TEMP% 副本启动，无 UI）
            if (args.Length >= 3
                && args[0].Equals(SelfRemoval.DropSelfArg, StringComparison.OrdinalIgnoreCase))
            {
                WriteLog("main: --drop-self mode");
                var parentPid = args.Length >= 4 && int.TryParse(args[3], out var pid) ? pid : 0;
                var removed = SelfRemoval.DropSelf(args[1], args[2], parentPid);
                WriteLog($"main: --drop-self finished, removed={removed}");
                return removed ? 0 : 3;
            }

            // 无头自检模式（仅自动化回归用）：
            //   --selftest "<fakeDir>"  : 跳过确认窗，走 结果窗（快捷回归）
            //   --selftest2 "<fakeDir>" : 走 确认窗 + 结果窗（完整绘制回归）
            var selfTestDir = args.Length >= 2
                && (args[0].Equals("--selftest", StringComparison.OrdinalIgnoreCase)
                    || args[0].Equals("--selftest2", StringComparison.OrdinalIgnoreCase))
                ? args[1]
                : null;
            var fullUiTest = args.Length >= 2
                && args[0].Equals("--selftest2", StringComparison.OrdinalIgnoreCase);
            if (selfTestDir != null)
            {
                AutoCloseMs = 300;
                WriteLog($"main: SELFTEST mode (fullUi={fullUiTest})");
            }

            // ── 常规卸载模式 ──
            var dir = selfTestDir ?? RegistryHelper.ReadInstalledDir();
            WriteLog($"main: installed dir = '{dir}'");

            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            {
                UninstallDialog.ShowInfo(L(
                    "未检测到 HITAPEX 的安装记录，可能已经卸载。",
                    "No installation of HITAPEX was found. It may already be uninstalled."));
                return 0;
            }

            bool confirmed;
            if (fullUiTest)
            {
                // 完整自检：真实弹出确认窗（自动关闭后视为已确认，仅走流程）
                _ = UninstallDialog.Confirm(
                    L("确定要卸载 HITAPEX 吗？", "Are you sure you want to uninstall HITAPEX?"),
                    L("将删除安装目录、桌面/开始菜单快捷方式、开机自启动与卸载注册表项。",
                      "This will remove the installation folder, shortcuts, auto-start entry and the uninstall registration."));
                confirmed = true;
            }
            else if (selfTestDir != null)
            {
                confirmed = true;
            }
            else
            {
                confirmed = UninstallDialog.Confirm(
                    L("确定要卸载 HITAPEX 吗？", "Are you sure you want to uninstall HITAPEX?"),
                    L("将删除安装目录、桌面/开始菜单快捷方式、开机自启动与卸载注册表项。",
                      "This will remove the installation folder, shortcuts, auto-start entry and the uninstall registration."));
            }

            if (!confirmed)
            {
                WriteLog("main: user cancelled");
                return 0;
            }

            // 自检模式跳过真实卸载，只验证窗口与流程
            var ok = selfTestDir != null || SafeRun(dir);
            if (selfTestDir != null)
                WriteLog("main: DRY-RUN — skip actual uninstall");
            WriteLog($"main: uninstall ok = {ok}");
            UninstallDialog.ShowResult(ok);
            return ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            WriteLog($"main: FATAL {ex}");
            SafeShowFatal(ex);
            return 1;
        }
    }

    /// <summary>构建标识，用于无头回归时区分二进制版本</summary>
    private const string BuildTag = "v5-arg-selftest";

    /// <summary>自检模式窗口自动关闭延迟（毫秒）；0 表示不自动关闭（正常交互）</summary>
    internal static int AutoCloseMs;

    /// <summary>写诊断日志（%TEMP%\hxp_uninst_log.txt），无头排障用</summary>
    internal static void WriteLog(string message)
    {
        try
        {
            var path = Path.Combine(Path.GetTempPath(), "hxp_uninst_log.txt");
            File.AppendAllText(path,
                $"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}");
        }
        catch (Exception)
        {
            // 日志失败不影响主流程
        }
    }

    private static void SafeShowFatal(Exception ex)
    {
        try
        {
            MessageBoxW(IntPtr.Zero,
                "HITAPEX 卸载程序启动失败（详见 %TEMP%\\hxp_uninst_log.txt）。\n\n" + ex.Message,
                "HITAPEX", 0x0000 | 0x0010 /*MB_OK|MB_ICONERROR*/);
        }
        catch
        {
            // 连消息框都失败则静默退出
        }
    }

    private static bool SafeRun(string dir)
    {
        try
        {
            return UninstallerCore.Run(dir) == 0;
        }
        catch (Exception ex)
        {
            WriteLog($"SafeRun: {ex}");
            return false;
        }
    }

    private static string L(string zh, string en) =>
        CultureInfo.CurrentUICulture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? zh : en;

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}