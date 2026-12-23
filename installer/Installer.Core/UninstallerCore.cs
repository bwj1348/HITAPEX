using System.Diagnostics;

namespace Installer.Core;

/// <summary>
/// 基础卸载：清自启动 → 删快捷方式 → 按登记清单删除产品文件 → 清理注册表卸载入口。
/// 当卸载器自身位于待删除的安装目录内时（安装目录中的 uninstall.exe）：
/// 先删除清单内其它文件，再由临时副本清除卸载器和空目录。
/// 注册表项保留到删除动作之后，作为 SelfRemoval 校验目标目录的安全锚点（P0-8）。
/// </summary>
public static class UninstallerCore
{
    /// <summary>
    /// 执行卸载流程。appDir 为安装目录（可来自注册表）；返回进程退出码（0 成功，2 目标不安全）。
    /// </summary>
    public static int Run(string? appDir)
    {
        var targetExists = !string.IsNullOrWhiteSpace(appDir) && Directory.Exists(appDir);

        // 任何副作用（计划任务、快捷方式、注册表）之前先做安全校验（P0-8）
        if (targetExists && !PathValidator.IsSafeUninstallTarget(appDir, out var reason))
        {
            Debug.WriteLine($"[Uninstall] 拒绝卸载 '{appDir}': {reason}");
            SelfRemoval.LogSink?.Invoke($"[Uninstall] 拒绝卸载 '{appDir}': {reason}");
            return 2;
        }

        InstallManifest? manifest = null;
        if (targetExists)
        {
            try
            {
                manifest = RegistryHelper.ReadManifest(appDir!);
                // 清单不可用时保留现场，不能从目录内容推测文件归属。
                if (manifest == null) return 2;
                foreach (var name in manifest.Files) InstallManifest.Resolve(appDir!, name);
            }
            catch (Exception ex)
            {
                SelfRemoval.LogSink?.Invoke(ex.Message);
                return 2;
            }
        }

        ScheduledTaskHelper.Disable();
        RegistryHelper.ClearAutoStart();

        ShortcutHelper.RemoveShortcuts();

        if (!targetExists)
        {
            RegistryHelper.RemoveUninstallEntry();
            return 0;
        }

        var targetDir = appDir!;
        var self = Environment.ProcessPath;
        var defer = self != null && IsSameFile(self, Path.Combine(targetDir, InstallManifest.Uninstaller));
        if (!manifest!.RemoveFiles(targetDir, defer)) return 3;

        if (defer)
            return SelfRemoval.DelegateSelfRemoval(targetDir, self!) ? 0 : 3;

        RegistryHelper.RemoveUninstallEntry();
        return 0;
    }

    private static bool IsSameFile(string a, string b)
    {
        try
        {
            return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
