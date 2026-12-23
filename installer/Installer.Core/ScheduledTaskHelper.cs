using System.Diagnostics;

namespace Installer.Core;

/// <summary>
/// 登录计划任务（Task Scheduler ONLOGON）自启动：由系统调度服务直接执行，
/// 不受任务管理器"启动应用"管理 / 系统启动优化 / 部分杀软启动抑制影响，
/// 作为 HKCU Run 的权威兜底自启动机制。
/// </summary>
public static class ScheduledTaskHelper
{
    public const string TaskName = "HITAPEX_Autostart";

    /// <summary>
/// 注册"登录时启动"计划任务（需要提权上下文调用，安装器/卸载器满足）。
/// /RL HIGHEST：Task Scheduler 服务(SYSTEM)以最高权限直接创建进程，不走桌面 UAC 流程
/// → 登录自启动不弹窗且主程序保持管理员权限。
/// </summary>
    public static bool Enable(string exePath)
    {
        // /TR 的引号转义：schtasks 参数解析用 \" 表示内层引号
        var args = $"/Create /F /TN {TaskName} /SC ONLOGON /TR \"\\\"{exePath}\\\"\" /RL HIGHEST";
        return RunSchTasks(args);
    }

    /// <summary>删除登录计划任务，返回是否成功。</summary>
    public static bool Disable()
    {
        return RunSchTasks($"/Delete /TN {TaskName} /F");
    }

    /// <summary>计划任务当前是否已注册。</summary>
    public static bool IsEnabled()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", $"/Query /TN {TaskName}")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            });
            if (p == null) return false;
            p.WaitForExit(8000);
            return p.ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool RunSchTasks(string args)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (p == null) return false;
            p.WaitForExit(10000);
            return p.ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}