using Microsoft.Win32;

namespace Installer.Core;

/// <summary>
/// 注册表操作：Windows 卸载入口（HKLM）与开机自启动（HKCU Run）。
/// </summary>
public static class RegistryHelper
{
    private const string UninstallKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\HITAPEX";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupApprovedKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string RunValueName = "HITAPEX";

    /// <summary>
    /// 写入 Windows "应用"列表卸载入口。uninstallerPath 为卸载程序路径（本安装器 exe 的完整路径）。
    /// </summary>
    public static void WriteUninstallEntry(string appDir, string uninstallerPath, string version, InstallManifest manifest)
    {
        using var key = Registry.LocalMachine.CreateSubKey(UninstallKeyPath);
        if (key == null) throw new IOException("Cannot create installation record.");

        var exe = Path.Combine(appDir, "HITAPEX.exe");

        key.SetValue("DisplayName", "HITAPEX");
        key.SetValue("DisplayVersion", string.IsNullOrWhiteSpace(version) ? "1.0.0" : version);
        key.SetValue("Publisher", "HITAPEX");
        key.SetValue("DisplayIcon", exe, RegistryValueKind.String);
        key.SetValue("UninstallString", $"\"{uninstallerPath}\" /uninstall");
        key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("EstimatedSize", 128, RegistryValueKind.DWord);
        key.SetValue("QuietUninstallString", $"\"{uninstallerPath}\" /uninstall");
        // 把规范化安装位置与文件清单一起原子写入，避免升级中途混用两次安装的记录。
        key.SetValue("InstallLocation", appDir);
        key.SetValue("InstalledFiles", new[] { Path.GetFullPath(appDir) }.Concat(manifest.Files).ToArray(),
            RegistryValueKind.MultiString);
    }

    internal static InstallManifest? ReadManifest(string directory)
    {
        using var key = Registry.LocalMachine.OpenSubKey(UninstallKeyPath);
        if (!PathValidator.IsSafeUninstallTarget(directory, key?.GetValue("InstallLocation") as string, out var reason))
            throw new IOException(reason);
        return DecodeManifest(directory, key?.GetValue("InstalledFiles"));
    }

    internal static InstallManifest? DecodeManifest(string directory, object? value) =>
        value switch
        {
            null => null, // 旧版本没有清单
            string[] files when files.Length > 1 &&
                Path.GetFullPath(directory).Equals(files[0], StringComparison.OrdinalIgnoreCase)
                => new InstallManifest(files.Skip(1)),
            _ => throw new InvalidDataException("Invalid installation record.")
        };

    /// <summary>
    /// 移除 Windows 卸载入口。
    /// </summary>
    public static void RemoveUninstallEntry()
    {
        try
        {
            Registry.LocalMachine.DeleteSubKeyTree(UninstallKeyPath, throwOnMissingSubKey: false);
        }
        catch (Exception)
        {
            // 键不存在或权限不足时忽略
        }
    }

    /// <summary>
    /// 读取已安装目录（HKLM 卸载项中记录）。供卸载模式定位安装位置。
    /// </summary>
    public static string? ReadInstalledDir()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(UninstallKeyPath);
            var dir = key?.GetValue("InstallLocation") as string;
            return string.IsNullOrWhiteSpace(dir) ? null : dir;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 移除开机自启动的 HKCU 注册表残留（旧版本曾以 HKCU Run 实现自启动）。
    /// 现行机制为登录计划任务（ScheduledTaskHelper），此处仅用于卸载/关闭时兼容清理历史残留。
    /// </summary>
    public static void ClearAutoStart()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
            key?.DeleteValue(RunValueName, throwOnMissingValue: false);
        }
        catch (Exception)
        {
            // 忽略
        }

        try
        {
            using var approved = Registry.CurrentUser.OpenSubKey(StartupApprovedKeyPath, writable: true);
            approved?.DeleteValue(RunValueName, throwOnMissingValue: false);
        }
        catch (Exception)
        {
            // 忽略
        }
    }
}