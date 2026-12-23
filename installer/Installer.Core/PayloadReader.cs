using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

namespace Installer.Core;

/// <summary>
/// 正式构建只允许读取安装器内嵌载荷。外置包仅限显式启用的 Debug 会话。
/// </summary>
public static class PayloadReader
{
    public const string EmbeddedResourceName = "Payload.payload.zip";
    private static readonly Assembly Source = Assembly.GetEntryAssembly() ?? typeof(PayloadReader).Assembly;

    // 程序集资源在进程内不可变。欢迎页、空间检查和安装阶段复用校验结果。
    private static readonly Lazy<bool> Verified = new(() =>
    {
        using var package = Source.GetManifestResourceStream(EmbeddedResourceName);
        using var digest = Source.GetManifestResourceStream("Payload.payload.sha256");
        if (package == null || digest == null) return false;
        using var reader = new StreamReader(digest);
        return Verify(package, reader.ReadToEnd().Trim());
    });

    internal static bool Verify(Stream package, string expected) =>
        expected.Length == 64 && Convert.ToHexString(SHA256.HashData(package))
            .Equals(expected, StringComparison.OrdinalIgnoreCase);

    public static Stream? OpenPackage() =>
        OpenPackage(Environment.ProcessPath, Environment.GetEnvironmentVariable("HITAPEX_DEBUG_PAYLOAD") == "1");

    internal static Stream? OpenPackage(string? executablePath, bool debugOptIn)
    {
#if DEBUG
        if (debugOptIn && executablePath != null)
        {
            var path = Path.Combine(Path.GetDirectoryName(executablePath)!, "payload.zip");
            if (File.Exists(path)) return File.OpenRead(path);
        }
#endif
        return Verified.Value ? Source.GetManifestResourceStream(EmbeddedResourceName) : null;
    }

    /// <summary>
    /// payload 中是否包含指定条目（如 HITAPEX.exe）。
    /// </summary>
    public static bool ContainsEntry(string entryFullName)
    {
        try
        {
            using var package = OpenPackage();
            if (package == null) return false;
            using var zip = new System.IO.Compression.ZipArchive(package, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true);
            return zip.GetEntry(entryFullName) != null;
        }
        catch (Exception)
        {
            return false;
        }
    }
}

/// <summary>
/// 从 payload 中提取主程序 exe 的 FileVersion（用于欢迎页版本展示与卸载注册表 DisplayVersion）。
/// </summary>
public static class VersionReader
{
    public static string? ReadVersion(Stream package)
    {
        try
        {
            using var zip = new System.IO.Compression.ZipArchive(package, System.IO.Compression.ZipArchiveMode.Read, leaveOpen: true);
            var entry = zip.GetEntry("HITAPEX.exe");
            if (entry == null) return null;

            var tmp = Path.Combine(Path.GetTempPath(), $"hxp_{Guid.NewGuid():N}.exe");
            try
            {
                using (var src = entry.Open())
                using (var dst = File.Create(tmp))
                    src.CopyTo(dst);
                return FileVersionInfo.GetVersionInfo(tmp).FileVersion;
            }
            finally
            {
                try { File.Delete(tmp); } catch (Exception) { }
            }
        }
        catch (Exception)
        {
            return null;
        }
    }
}