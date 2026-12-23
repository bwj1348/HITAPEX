namespace Installer.Core.Models;

/// <summary>
/// 安装进度快照，通过 IProgress&lt;InstallProgress&gt; 上报给 UI。
/// </summary>
public sealed record InstallProgress(
    double Percent,     // 0~100
    long BytesDone,     // 已完成字节数（累计）
    long TotalBytes,    // 总字节数
    string CurrentFile) // 正在解压的文件（zip 相对路径）
{
    public static InstallProgress Completed(long total) => new(100, total, total, string.Empty);
}