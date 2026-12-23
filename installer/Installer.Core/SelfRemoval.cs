using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Installer.Core;

/// <summary>
/// 处理"卸载程序自身位于待删除的安装目录内"的场景：
/// 复制当前卸载器到 %TEMP%，由副本延迟删除原 exe 与安装目录（对齐 Inno unins000 自删除机制，
/// 避免运行中的 exe 阻止目录删除）。
/// 要点：
/// 1) 副本用 CreateProcess（UseShellExecute=false）启动——父进程已提权（requireAdministrator）
///    时子进程直接继承提升令牌，规避 ShellExecute 二次应用清单导致的 UAC 弹窗或
///    Windows 设置卸载等非交互上下文下的静默启动失败；
/// 2) 副本轮询等待原进程退出（而非固定延时），缩小在 Windows 设置卸载 job object 内被连带回收的窗口；
/// 3) 删除仍失败时以 MoveFileEx 标记"重启时删除"兜底，仅调度卸载器本身。
/// </summary>
public static class SelfRemoval
{
    /// <summary>副本自删除模式的命令行参数</summary>
    public const string DropSelfArg = "--drop-self";

    /// <summary>诊断日志接收器（由卸载器入口注入，写入其日志文件）</summary>
    public static Action<string>? LogSink { get; set; }

    private static void Log(string message)
    {
        System.Diagnostics.Debug.WriteLine($"[SelfRemoval] {message}");
        try
        {
            LogSink?.Invoke($"[SelfRemoval] {message}");
        }
        catch (Exception)
        {
            // 日志失败不影响卸载
        }
    }

    /// <summary>
    /// 把"删除 selfExe 及空的 appDir"委托给 %TEMP% 中的副本执行。
    /// 调用后调用方应立即退出当前进程，副本稍后自行完成清理。
    /// </summary>
    internal static bool DelegateSelfRemoval(string appDir, string selfExe)
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"hxp_uninst_{Guid.NewGuid():N}.exe");
        File.Copy(selfExe, tmp, overwrite: true);

        // UseShellExecute=false：CreateProcess 不重评估 exe 的 requestedExecutionLevel，
        // 子进程直接继承父进程（已提权）令牌 → 无二次 UAC、在设置卸载上下文也能可靠启动。
        try
        {
            using var child = Process.Start(new ProcessStartInfo
            {
                FileName = tmp,
                WorkingDirectory = Path.GetTempPath(),
                Arguments = $"{DropSelfArg} \"{selfExe}\" \"{appDir}\" {Environment.ProcessId}",
                UseShellExecute = false,
                CreateNoWindow = true
            });
            if (child != null) return true;
        }
        catch (Exception ex)
        {
            Log(ex.Message);
        }

        TryDeleteFile(tmp);
        if (!ScheduleUninstallerDeletion(appDir, selfExe)) return false;
        RegistryHelper.RemoveUninstallEntry();
        return true;
    }

    /// <summary>
    /// 副本入口：等待原卸载器退出后，删除原 exe、安装目录与自身副本（无 UI）。
    /// 只允许删除与 HKLM 登记一致、且原卸载器确实位于其中的安装目录（P0-8）。
    /// </summary>
    /// <returns>是否完成卸载器清理或重启调度（拒绝或失败返回 false）</returns>
    public static bool DropSelf(string originalExe, string appDir, int parentPid)
    {
        try
        {
            // 安全闸门：拒绝盘符根、Windows/系统/用户关键目录，以及与注册表登记不一致的目录
            if (!PathValidator.IsSafeUninstallTarget(appDir, out var reason))
            {
                Log($"拒绝删除目录 '{appDir}': {reason}");
                return false;
            }

            // 自删除模式只用于“卸载器位于安装目录内”的场景
            if (!IsRegisteredUninstaller(appDir, originalExe))
            {
                Log($"拒绝删除：原卸载器 '{originalExe}' 不在目标目录 '{appDir}' 内");
                return false;
            }

            // 等待原进程退出以释放其 EXE 句柄；轮询而非固定延时，尽快动手减少被外部 job 回收的窗口
            if (parentPid > 0)
            {
                for (var i = 0; i < 100; i++)
                {
                    if (ProcessExited(parentPid))
                        break;
                    Thread.Sleep(50);
                }
            }
            else if (originalExe.Length > 0)
            {
                Thread.Sleep(500);
            }

            if (!IsRegisteredUninstaller(appDir, originalExe)) return false;
            for (var attempt = 0; attempt < 5 && File.Exists(originalExe); attempt++)
            {
                TryDeleteFile(originalExe);
                if (File.Exists(originalExe)) Thread.Sleep(300);
            }
            if (File.Exists(originalExe) && !ScheduleUninstallerDeletion(appDir, originalExe))
                return false;

            InstallManifest.RemoveEmptyDirectories(appDir, [InstallManifest.Uninstaller]);
            RegistryHelper.RemoveUninstallEntry();
            return true;
        }
        finally
        {
            // 无论成功、拒绝还是异常，都清理 %TEMP% 中的副本自身
            DeleteSelfCopy();
        }
    }

    /// <summary>删除 %TEMP% 副本自身：当前进程占用自身文件，交由脱离的 cmd 稍后执行。</summary>
    private static void DeleteSelfCopy()
    {
        try
        {
            var me = Environment.ProcessPath;
            if (string.IsNullOrEmpty(me) || !File.Exists(me))
                return;

            // 仅允许删除 %TEMP% 中的副本：避免被直接调用时误删安装目录内的卸载器
            var tempRoot = Path.GetFullPath(Path.GetTempPath())
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            var meFull = Path.GetFullPath(me);
            if (!meFull.StartsWith(tempRoot, StringComparison.OrdinalIgnoreCase))
            {
                Log($"跳过自删除：当前进程不在临时目录 ({meFull})");
                return;
            }

            Process.Start(new ProcessStartInfo("cmd.exe",
                $"/c timeout /t 1 /nobreak >nul & del /f /q \"{meFull}\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            });
        }
        catch (Exception)
        {
            // 忽略：temp 残留不影响卸载结果
        }
    }

    private static bool IsRegisteredUninstaller(string dir, string filePath)
    {
        try
        {
            return RegistryHelper.ReadManifest(dir) != null &&
                IsUninstallerPath(dir, filePath);
        }
        catch (Exception) { return false; }
    }

    internal static bool IsUninstallerPath(string dir, string filePath) =>
        string.Equals(InstallManifest.Resolve(dir, InstallManifest.Uninstaller),
            Path.GetFullPath(filePath), StringComparison.OrdinalIgnoreCase);

    // 重启兜底也只允许处理已登记的卸载器，绝不扫描目录。
    private static bool ScheduleUninstallerDeletion(string dir, string filePath) =>
        IsRegisteredUninstaller(dir, filePath) &&
        MoveFileExW(Path.GetFullPath(filePath), null, MOVEFILE_DELAY_UNTIL_REBOOT);

    private static bool ProcessExited(int pid)
    {
        var handle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        if (handle == IntPtr.Zero)
            return true; // 进程不存在或无权访问 = 已退出

        try
        {
            return !GetExitCodeProcess(handle, out var code) || code != STILL_ACTIVE;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception)
        {
            // 忽略
        }
    }

    // ═══════════════════════════════════════════════════════════════
    // kernel32
    // ═══════════════════════════════════════════════════════════════

    private const uint MOVEFILE_DELAY_UNTIL_REBOOT = 0x00000004;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint STILL_ACTIVE = 259;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern bool MoveFileExW(string lpExistingFileName, string? lpNewFileName, uint dwFlags);

    [DllImport("kernel32.dll")]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll")]
    private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr hObject);
}