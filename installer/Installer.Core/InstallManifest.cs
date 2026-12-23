using System.IO.Compression;

namespace Installer.Core;

/// <summary>从安装载荷生成相对路径清单。卸载只信任 HKLM 中与该安装目录绑定的记录。</summary>
public sealed class InstallManifest
{
    public const string MainExe = "HITAPEX.exe";
    public const string Uninstaller = "uninstall.exe";
    private readonly HashSet<string> _files = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyCollection<string> Files => _files;

    internal InstallManifest(IEnumerable<string> names)
    {
        foreach (var name in names)
        {
            var path = Normalize(name);
            if (!_files.Add(path)) throw new InvalidDataException("Duplicate package entry.");
        }
        if (!_files.Contains(MainExe) || !_files.Contains(Uninstaller))
            throw new InvalidDataException("Missing application or uninstaller.");
    }

    public static InstallManifest FromPackage(Stream package)
    {
        using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        var names = new List<string>();
        foreach (var entry in zip.Entries)
        {
            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Normalize(entry.FullName[..^1]);
                continue;
            }
            if (entry.Length == 0 && (entry.FullName.Equals(MainExe, StringComparison.OrdinalIgnoreCase) ||
                entry.FullName.Equals(Uninstaller, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Empty executable.");
            names.Add(entry.FullName);
        }
        return new InstallManifest(names);
    }

    private static string Normalize(string name)
    {
        var path = name.Replace('/', '\\');
        foreach (var part in path.Split('\\'))
        {
            if (part.Length == 0 || part.EndsWith('.') || part.EndsWith(' ') ||
                part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException("Invalid relative path.");
        }
        return path;
    }

    // 逐级检查目录，禁止通过 junction 或符号链接进入安装树以外的位置。
    internal static void CheckDirectory(string path)
    {
        for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
        {
            var attr = Attributes(dir.FullName);
            if (attr.HasValue && (attr.Value & (FileAttributes.Directory | FileAttributes.ReparsePoint))
                != FileAttributes.Directory)
                throw new IOException($"Unsafe directory: {dir.FullName}");
        }
    }

    private static FileAttributes? Attributes(string path)
    {
        try { return File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    internal static string Resolve(string root, string name)
    {
        var path = Path.Combine(Path.GetFullPath(root), Normalize(name));
        CheckDirectory(Path.GetDirectoryName(path)!);
        var attr = Attributes(path);
        if (attr.HasValue && (attr.Value & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new IOException($"Unsafe file: {path}");
        return path;
    }

    internal static void RemoveEmptyDirectories(string root, IEnumerable<string> names)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { full };
        foreach (var name in names)
        {
            var dir = Path.GetDirectoryName(Path.Combine(full, Normalize(name)));
            while (dir != null && dirs.Add(dir)) dir = Path.GetDirectoryName(dir);
        }
        foreach (var dir in dirs.OrderByDescending(d => d.Length))
        {
            try
            {
                CheckDirectory(dir);
                if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                    Directory.Delete(dir, recursive: false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 新增内容或占用不构成递归清理的理由。
            }
        }
    }

    // 供安装器在写入注册信息失败时只撤回本次载荷。
    public bool RollbackInstall(string root) => RemoveFiles(root, false);

    internal bool RemoveFiles(string root, bool keepUninstaller)
    {
        var names = _files.Where(name => !keepUninstaller ||
            !name.Equals(Uninstaller, StringComparison.OrdinalIgnoreCase)).ToArray();
        foreach (var name in names) Resolve(root, name);
        foreach (var name in names)
        {
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    var path = Resolve(root, name);
                    if (Attributes(path).HasValue) File.Delete(path);
                    break;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (attempt == 2) return false;
                    Thread.Sleep(250);
                }
            }
        }
        RemoveEmptyDirectories(root, names);
        return true;
    }
}
