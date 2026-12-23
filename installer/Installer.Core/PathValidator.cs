namespace Installer.Core;

/// <summary>
/// 安装路径校验器：
/// 空值 / 非法字符 / 非绝对路径 / 盘符根 / Windows 系统目录 / 磁盘可用空间。
/// </summary>
public static class PathValidator
{
    /// <summary>
    /// 校验安装路径。requiredBytes 为本次安装所需磁盘空间（payload 总大小），用于可用空间预检查。
    /// </summary>
    public static PathValidationResult Validate(string rawPath, long requiredBytes)
        => Validate(rawPath, requiredBytes, RegistryHelper.ReadInstalledDir());

    internal static PathValidationResult Validate(string rawPath, long requiredBytes, string? registeredDir)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
            return new PathValidationResult(false, "Setup.ErrEmpty");

        // 非法字符（含 Path.GetInvalidPathChars 以外的路径段禁用字符）
        foreach (var c in rawPath)
        {
            if (Path.GetInvalidPathChars().Contains(c) || c is '*' or '?' or '"' or '<' or '>' or '|')
                return new PathValidationResult(false, "Setup.ErrInvalidChars");
        }

        // ':' 仅允许出现在盘符位置（形如 C:\ 的单冒号），其余一律非法
        var colonCount = rawPath.Count(ch => ch == ':');
        if (colonCount > 0 && (colonCount > 1 || rawPath.Length < 3 || rawPath[1] != ':'
                               || (rawPath[2] != '\\' && rawPath[2] != '/')))
            return new PathValidationResult(false, "Setup.ErrInvalidChars");

        // 要求用户输入绝对路径（拒绝纯相对路径，避免安装到进程 CWD，提权后 CWD 常为 System32）
        if (!Path.IsPathFullyQualified(rawPath.Trim()))
            return new PathValidationResult(false, "Setup.ErrNotRooted");

        string full;
        try
        {
            full = Path.GetFullPath(rawPath.Trim());
        }
        catch (Exception)
        {
            return new PathValidationResult(false, "Setup.ErrNotRooted");
        }

        var root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root))
            return new PathValidationResult(false, "Setup.ErrNotRooted");

        // 不允许安装到盘符根（如 C:\）
        if (full.TrimEnd('\\', '/').Equals(root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
            return new PathValidationResult(false, "Setup.ErrDriveRoot");

        // 不允许安装到 Windows 系统目录（包括 C:\Windows 本身）
        var windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var windirFull = Path.GetFullPath(windir)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var normalized = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (normalized.Equals(windirFull, StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith(windirFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return new PathValidationResult(false, "Setup.ErrSystemDir");
        }

        if (EnumerateProtectedDirectories().Contains(normalized, StringComparer.OrdinalIgnoreCase))
            return new PathValidationResult(false, "Setup.ErrSystemDir");

        try
        {
            InstallManifest.CheckDirectory(normalized);
            if (Directory.Exists(normalized) && Directory.EnumerateFileSystemEntries(normalized).Any() &&
                !(IsSafeUninstallTarget(normalized, registeredDir, out _) && IsExistingInstall(normalized)))
                return new PathValidationResult(false, "Setup.ErrNotEmpty");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new PathValidationResult(false, "Setup.ErrUnsafePath");
        }

        // 磁盘可用空间预检查（软性：识别不出磁盘则放行，安装前 FileInstaller 仍会再校验）
        try
        {
            var drive = new DriveInfo(root);
            if (drive.IsReady && drive.AvailableFreeSpace < requiredBytes)
            {
                var needMb = (long)Math.Ceiling(requiredBytes / 1024.0 / 1024.0);
                return new PathValidationResult(false, "Setup.ErrNoSpace", needMb.ToString());
            }
        }
        catch (Exception)
        {
            return new PathValidationResult(false, "Setup.ErrNoDrive");
        }

        // 成功时返回规范化路径（去掉尾部目录分隔符），供调用方写回目标目录
        return new PathValidationResult(
            true,
            NormalizedPath: full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
    }

    /// <summary>
    /// 卸载/自删除目标目录安全校验（读取 HKLM 登记的安装位置）。
    /// </summary>
    public static bool IsSafeUninstallTarget(string? appDir, out string reason) =>
        IsSafeUninstallTarget(appDir, RegistryHelper.ReadInstalledDir(), out reason);

    /// <summary>
    /// 卸载/自删除目标目录安全校验：
    /// 只允许删除“与已登记安装位置一致”的目录，且拒绝盘符根、Windows 目录
    /// 与系统/用户关键目录本身。失败时 reason 给出拒绝原因（供日志排查）。
    /// </summary>
    /// <param name="registeredDir">已登记的安装位置；为空表示无登记，直接拒绝</param>
    public static bool IsSafeUninstallTarget(string? appDir, string? registeredDir, out string reason)
    {
        reason = string.Empty;

        if (string.IsNullOrWhiteSpace(appDir))
        {
            reason = "路径为空";
            return false;
        }

        string full;
        try
        {
            full = Path.GetFullPath(appDir.Trim());
        }
        catch (Exception ex)
        {
            reason = $"路径无法规范化: {ex.Message}";
            return false;
        }

        var root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root))
        {
            reason = "无法识别盘符";
            return false;
        }

        var normalized = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (normalized.Equals(
                root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase))
        {
            reason = "不允许删除盘符根目录";
            return false;
        }

        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (!string.IsNullOrWhiteSpace(windows))
        {
            var windowsFull = NormalizeDirectory(windows);
            if (normalized.Equals(windowsFull, StringComparison.OrdinalIgnoreCase) ||
                normalized.StartsWith(windowsFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                reason = "不允许删除 Windows 系统目录";
                return false;
            }
        }

        foreach (var protectedDir in EnumerateProtectedDirectories())
        {
            if (normalized.Equals(protectedDir, StringComparison.OrdinalIgnoreCase))
            {
                reason = $"不允许删除关键目录: {protectedDir}";
                return false;
            }
        }

        // 目标必须与登记的 InstallLocation 完全一致，否则拒绝
        if (string.IsNullOrWhiteSpace(registeredDir))
        {
            reason = "未找到已登记的安装位置";
            return false;
        }

        string registeredFull;
        try
        {
            registeredFull = NormalizeDirectory(registeredDir);
        }
        catch (Exception ex)
        {
            reason = $"登记的安装位置无效: {ex.Message}";
            return false;
        }

        if (!normalized.Equals(registeredFull, StringComparison.OrdinalIgnoreCase))
        {
            reason = $"目标目录与登记安装位置不一致（登记: {registeredFull}）";
            return false;
        }

        try
        {
            InstallManifest.CheckDirectory(normalized);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            reason = ex.Message;
            return false;
        }
        return true;
    }

    private static string NormalizeDirectory(string path) =>
        Path.GetFullPath(path)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

    /// <summary>系统/用户关键目录本身不允许作为卸载目标（其子目录可以）。</summary>
    private static IEnumerable<string> EnumerateProtectedDirectories()
    {
        var folders = new[]
        {
            Environment.SpecialFolder.Windows,
            Environment.SpecialFolder.System,
            Environment.SpecialFolder.SystemX86,
            Environment.SpecialFolder.ProgramFiles,
            Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.CommonProgramFiles,
            Environment.SpecialFolder.CommonProgramFilesX86,
            Environment.SpecialFolder.CommonApplicationData,
            Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolder.Desktop,
            Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.MyDocuments,
            Environment.SpecialFolder.MyMusic,
            Environment.SpecialFolder.MyPictures,
            Environment.SpecialFolder.MyVideos,
            Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolder.ApplicationData,
            Environment.SpecialFolder.CommonDocuments,
        };

        foreach (var folder in folders)
        {
            string path;
            try
            {
                path = Environment.GetFolderPath(folder);
            }
            catch (Exception)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(path))
                continue;

            string normalized;
            try
            {
                normalized = NormalizeDirectory(path);
            }
            catch (Exception)
            {
                continue;
            }

            yield return normalized;
        }

        // 临时目录本身同样禁止删除
        string? normalizedTemp = null;
        try
        {
            var temp = Path.GetTempPath();
            if (!string.IsNullOrWhiteSpace(temp))
                normalizedTemp = NormalizeDirectory(temp);
        }
        catch (Exception)
        {
            // 忽略
        }

        if (!string.IsNullOrEmpty(normalizedTemp))
            yield return normalizedTemp;
    }

    /// <summary>
    /// 判断目标目录是否已存在主程序（升级场景）。
    /// </summary>
    public static bool IsExistingInstall(string destDir)
    {
        try
        {
            return File.Exists(Path.Combine(destDir, "HITAPEX.exe"));
        }
        catch (Exception)
        {
            return false;
        }
    }
}