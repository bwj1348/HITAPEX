using System;
using System.IO;

namespace HITAPEX.Setup.Services;

/// <summary>
/// 静默更新（/update）IPC 助手：
/// 安装器把真实解压进度写入临时文件，主程序轮询该文件在进度弹窗中展示百分比；
/// 异常与关键步骤写入日志，主程序失败时引导用户查看。
/// </summary>
public static class SilentUpdateProgress
{
    /// <summary>进度文件：主程序轮询此文件显示真实百分比（0~100）</summary>
    public static string ProgressPath => Path.Combine(Path.GetTempPath(), "hxp_update_progress.txt");

    /// <summary>静默更新日志：失败时主程序提示用户查看此文件定位原因</summary>
    public static string LogPath => Path.Combine(Path.GetTempPath(), "hxp_update_setup.log");

    /// <summary>写进度（0~100 夹紧），失败静默忽略</summary>
    public static void Write(int percent)
    {
        try
        {
            File.WriteAllText(ProgressPath, Math.Clamp(percent, 0, 100).ToString());
        }
        catch (Exception)
        {
        }
    }

    /// <summary>追加写日志行</summary>
    public static void Log(string message)
    {
        try
        {
            File.AppendAllText(LogPath, $"[{DateTime.Now:HH:mm:ss}] {message}{Environment.NewLine}");
        }
        catch (Exception)
        {
        }
    }

    /// <summary>清空残留进度（每次静默更新开始前调用）</summary>
    public static void Reset()
    {
        try
        {
            if (File.Exists(ProgressPath)) File.Delete(ProgressPath);
        }
        catch (Exception)
        {
        }
    }
}