using System.IO.Compression;
using Installer.Core.Models;

namespace Installer.Core;

public sealed class InstallResult
{
    public bool Success { get; init; }
    public bool Cancelled { get; init; }
    public string? Error { get; init; }

    public static InstallResult Ok() => new() { Success = true };
    public static InstallResult CancelledResult() => new() { Cancelled = true };
    public static InstallResult Fail(string error) => new() { Error = error };
}

/// <summary>
/// 流式解压引擎：直接把 payload.zip 逐条解压到目标目录，边读边写、逐文件上报进度；
/// 取消或失败时清理本次已创建的文件与目录（升级场景的备份还原由上层 BackupManager 负责）。
/// 内存峰值 ≈ 单个文件大小，杜绝整包读入内存。
/// </summary>
public static class FileInstaller
{
    private const int BufferSize = 81920;

    /// <summary>
    /// 预扫描 payload 总字节数（用于磁盘空间预检查与进度分母）。无法解析返回 null。
    /// </summary>
    public static long? GetTotalBytes(Stream package)
    {
        try
        {
            using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
            return zip.Entries.Sum(e => e.Length);
        }
        catch (Exception)
        {
            return null;
        }
    }

    public static async Task<InstallResult> InstallAsync(
        Stream package, string destDir, IProgress<InstallProgress>? progress, CancellationToken ct,
        BackupManager? upgrade = null)
    {
        var createdFiles = new List<string>();
        var createdDirs = new List<string>();

        try
        {
            using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: false);
            long total = zip.Entries.Sum(e => e.Length);
            long before = 0;

            var destFull = Path.GetFullPath(destDir);
            ct.ThrowIfCancellationRequested();
            InstallManifest.CheckDirectory(destFull);
            if (Directory.Exists(destFull) && Directory.EnumerateFileSystemEntries(destFull).Any() &&
                upgrade?.IsFor(destFull) != true)
                return InstallResult.Fail("Setup.ErrNotEmpty");

            // 前置磁盘空间校验
            if (total > 0)
            {
                var root = Path.GetPathRoot(destFull);
                if (!string.IsNullOrEmpty(root))
                {
                    try
                    {
                        var di = new DriveInfo(root);
                        if (di.IsReady && di.AvailableFreeSpace < total)
                            return InstallResult.Fail("Setup.ErrNoSpace");
                    }
                    catch (Exception)
                    {
                        // 识别不出磁盘（如网络路径），放行，写失败时再报错
                    }
                }
            }

            if (!Directory.Exists(destFull))
            {
                Directory.CreateDirectory(destFull);
                createdDirs.Add(destFull);
            }

            foreach (var entry in zip.Entries)
            {
                ct.ThrowIfCancellationRequested();
                if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) continue;
                var target = InstallManifest.Resolve(destFull, entry.FullName);
                var fileDir = Path.GetDirectoryName(target)!;
                CreateDirSafe(fileDir, createdDirs);

                using var src = entry.Open();
                // 即使校验后出现同名文件也不覆盖。只有独占创建成功才能加入回滚清单。
                using var dst = new FileStream(target, FileMode.CreateNew, FileAccess.Write,
                    FileShare.None, BufferSize, FileOptions.SequentialScan);
                createdFiles.Add(target);
                await CopyCoreAsync(entry, src, dst, before, total, progress, ct);
                before += entry.Length;
            }

            return InstallResult.Ok();
        }
        catch (InvalidDataException)
        {
            CleanupCreated(createdFiles, createdDirs);
            return InstallResult.Fail("Setup.ErrBadEntry");
        }
        catch (OperationCanceledException)
        {
            CleanupCreated(createdFiles, createdDirs);
            return InstallResult.CancelledResult();
        }
        catch (Exception ex)
        {
            CleanupCreated(createdFiles, createdDirs);
            return InstallResult.Fail($"Setup.ErrUnknown:{ex.Message}");
        }
    }

    // ═══════════════════════════════════════════════════════════════
    // 内部实现
    // ═══════════════════════════════════════════════════════════════

    private static async Task CopyCoreAsync(
        ZipArchiveEntry entry, Stream src, Stream dst, long before, long total,
        IProgress<InstallProgress>? progress, CancellationToken ct)
    {
        var buffer = new byte[BufferSize];
        long written = 0;
        int read;
        while ((read = await src.ReadAsync(buffer, ct)) > 0)
        {
            await dst.WriteAsync(buffer.AsMemory(0, read), ct);
            written += read;
            progress?.Report(new InstallProgress(
                total > 0 ? Math.Min(100.0, (before + written) / (double)total * 100.0) : 0,
                before + written, total, entry.FullName));
        }
    }

    private static void CreateDirSafe(string dir, List<string> createdDirs)
    {
        if (Directory.Exists(dir)) return;
        try
        {
            Directory.CreateDirectory(dir);
            createdDirs.Add(dir);
        }
        catch (PathTooLongException)
        {
            Directory.CreateDirectory(@"\\?\" + Path.GetFullPath(dir));
        }
    }

    /// <summary>
    /// 删除本次创建的文件（倒序）与目录（空目录，倒序），吞掉权限/占用异常。
    /// </summary>
    private static void CleanupCreated(List<string> files, List<string> dirs)
    {
        for (var i = files.Count - 1; i >= 0; i--)
        {
            var f = files[i];
            try
            {
                InstallManifest.CheckDirectory(Path.GetDirectoryName(f)!);
                File.Delete(f);
            }
            catch (Exception) { }
        }

        for (var i = dirs.Count - 1; i >= 0; i--)
        {
            var d = dirs[i];
            try
            {
                InstallManifest.CheckDirectory(d);
                if (Directory.Exists(d))
                {
                    // 仅删除空目录，非空则跳过（避免误删预存内容）
                    if (!Directory.EnumerateFileSystemEntries(d).Any())
                        Directory.Delete(d);
                }
            }
            catch (Exception) { }
        }
    }
}