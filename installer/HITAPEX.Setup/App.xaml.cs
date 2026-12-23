using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using HITAPEX.Setup.Models;
using HITAPEX.Setup.Services;
using HITAPEX.Setup.Views;
using Installer.Core;

namespace HITAPEX.Setup;

public partial class App : Application
{
    /// <summary>全局安装上下文（唯一数据源）</summary>
    public static InstallContext Context { get; } = new();

    /// <summary>是否静默更新模式（/update）：禁止一切弹窗，异常仅写日志</summary>
    private static bool _silentMode;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 无窗口异常兜底：任何未处理异常不允许直接崩溃
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            SilentUpdateProgress.Log(args.ExceptionObject?.ToString() ?? "unknown");
            if (!_silentMode)
                MessageBox.Show(args.ExceptionObject.ToString(), "Fatal Error", MessageBoxButton.OK, MessageBoxImage.Error);
        };

        // 本地化：默认跟随系统 UI 语言（安装向导欢迎页可切换；卸载流程仅用系统语言）
        var lang = DetectInitialLanguage();
        LocalizationService.Instance.Initialize(lang);

        // 卸载模式：Windows 设置页通过 UninstallString("...exe" /uninstall) 唤起
        if (e.Args.Any(a => a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)
                         || a.Equals("--uninstall", StringComparison.OrdinalIgnoreCase)))
        {
            RunUninstall();
            Shutdown(0);
            return;
        }

        Context.SetLanguage(lang);

        // 静默更新模式：主程序检查到新版本下载本安装包后以 /update 唤起。
        // 不创建任何窗口，直接按注册表已有安装目录升级，退出码回传给主程序。
        var updateIndex = Array.FindIndex(e.Args, a =>
            a.Equals("/update", StringComparison.OrdinalIgnoreCase)
            || a.Equals("--update", StringComparison.OrdinalIgnoreCase));

        if (updateIndex >= 0)
        {
            _silentMode = true;

            // 关键：切换工作目录离开安装目录。进程的当前目录无法被重命名，
            // 若继承自主程序的安装目录，后续备份改名必然失败。
            try
            {
                Directory.SetCurrentDirectory(Path.GetTempPath());
            }
            catch (Exception ex)
            {
                SilentUpdateProgress.Log($"切换工作目录失败: {ex.Message}");
            }

            // 可选参数：发起更新的主程序 PID，用于在备份前等待它完全退出
            var parentPid = 0;
            if (e.Args.Length > updateIndex + 1
                && int.TryParse(e.Args[updateIndex + 1], out var pid))
            {
                parentPid = pid;
            }

            _ = RunSilentUpdateAsync(parentPid);
            return;
        }

        var window = new MainWindow { DataContext = Context };
        window.Show();
    }

    /// <summary>
    /// 静默更新入口：显示迷你进度窗，无向导界面，按注册表旧安装目录执行升级，
    /// 完成后拉起主程序并以退出码退出。
    /// </summary>
    private static async Task RunSilentUpdateAsync(int parentPid)
    {
        int code = 1;
        SilentProgressWindow? progressWin = null;
        try
        {
            progressWin = new SilentProgressWindow();
            progressWin.Show();

            var main = new MainWindow { DataContext = Context };
            code = await main.RunSilentUpdateAsync(parentPid);
        }
        catch (Exception ex)
        {
            SilentUpdateProgress.Log(ex.ToString());
            code = 4;
        }

        // 让"完成/满条"状态短暂可见，避免进度窗一闪而过
        if (code == 0 || code == 2)
            await Task.Delay(700);

        progressWin?.Close();
        RestartMainApp(code);
        Application.Current.Shutdown(code);
    }

    /// <summary>
    /// 静默更新完成后拉起主程序（成功=新版；失败已还原=旧版；无已有安装则跳过）。
    /// </summary>
    private static void RestartMainApp(int code)
    {
        try
        {
            if (code == 1) return; // 未找到已有安装，无法确定目标
            if (code == 5) return; // 主程序未退出，避免重复拉起窗口
            if (HITAPEX.Setup.MainWindow.IsMainAppRunning()) return; // 已有实例在运行

            var dir = RegistryHelper.ReadInstalledDir();
            var exe = Path.Combine(dir ?? string.Empty, "HITAPEX.exe");
            if (File.Exists(exe))
                Process.Start(new ProcessStartInfo { FileName = exe, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SilentUpdateProgress.Log($"拉起主程序失败: {ex.Message}");
        }
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        SilentUpdateProgress.Log(e.Exception.ToString());
        if (!_silentMode)
            MessageBox.Show(e.Exception.ToString(), "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }

    private static string DetectInitialLanguage()
    {
        var name = CultureInfo.CurrentUICulture.Name;
        return name.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh-CN" : "en-US";
    }

    private static void RunUninstall()
    {
        var dir = RegistryHelper.ReadInstalledDir();

        try
        {
            var code = UninstallerCore.Run(dir);
            MessageBox.Show(
                code == 0 ? Loc("Uninstall.Done") : Loc("Uninstall.Partial"),
                "HITAPEX",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                string.Format(Loc("Uninstall.Failed"), ex.Message),
                "HITAPEX",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private static string Loc(string key) => LocalizationService.Instance[key];
}