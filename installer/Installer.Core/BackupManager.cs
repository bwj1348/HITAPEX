namespace Installer.Core;

/// <summary>只移动产品文件，用户文件始终留在原位。不会遍历或删除其他备份。</summary>
public sealed class BackupManager
{
    private readonly string _target;
    private readonly string _backup;
    private readonly bool _legacy;
    private readonly List<string> _moved = [];

    private BackupManager(string target, bool legacy)
    {
        _target = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        _backup = _target + (legacy ? ".legacy-" : ".backup-") + Guid.NewGuid().ToString("N");
        _legacy = legacy;
    }

    internal bool IsFor(string directory) =>
        _target.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)), StringComparison.OrdinalIgnoreCase);

    public static BackupManager? BackupExisting(string target, InstallManifest incoming)
    {
        if (!Directory.Exists(target) || !Directory.EnumerateFileSystemEntries(target).Any()) return null;
        if (!PathValidator.IsExistingInstall(target)) throw new IOException("Setup.ErrNotEmpty");
        return MoveOwnedFiles(target, incoming, RegistryHelper.ReadManifest(target));
    }

    internal static BackupManager MoveOwnedFiles(string target, InstallManifest incoming, InstallManifest? previous)
    {
        // 旧版只有 HKLM 安装登记。仅移走与新包同名的文件，保留这份迁移备份。
        var backup = new BackupManager(target, previous == null);
        try
        {
            foreach (var name in (previous ?? incoming).Files)
            {
                var source = InstallManifest.Resolve(target, name);
                if (!File.Exists(source)) continue;
                var dest = InstallManifest.Resolve(backup._backup, name);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Move(source, dest);
                backup._moved.Add(name);
            }
            return backup;
        }
        catch
        {
            if (!backup.Restore())
                throw new InvalidOperationException($"Backup recovery required: {backup._backup}");
            throw;
        }
    }

    public bool Restore()
    {
        try
        {
            foreach (var name in _moved)
            {
                var source = InstallManifest.Resolve(_backup, name);
                var dest = InstallManifest.Resolve(_target, name);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Move(source, dest); // 不覆盖期间新增的文件
            }
            InstallManifest.RemoveEmptyDirectories(_backup, _moved);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void Commit()
    {
        if (_legacy) return;
        foreach (var name in _moved)
        {
            try { File.Delete(InstallManifest.Resolve(_backup, name)); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 占用时保留单个文件，不扩大清理范围。
            }
        }
        InstallManifest.RemoveEmptyDirectories(_backup, _moved);
    }
}
