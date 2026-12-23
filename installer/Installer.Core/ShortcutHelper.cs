using System.Runtime.InteropServices;
using System.Text;

namespace Installer.Core;

/// <summary>
/// 桌面/开始菜单快捷方式创建与移除。
/// 采用 Shell32 IShellLink 静态 COM 互操作（ComImport），不依赖 dynamic/脚本宿主，
/// 兼容 NativeAOT 预编译（供轻量化卸载器使用）。
/// </summary>
public static class ShortcutHelper
{
    private const string AppName = "HITAPEX";

    /// <summary>桌面快捷方式路径</summary>
    public static string DesktopLnkPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{AppName}.lnk");

    /// <summary>开始菜单快捷方式路径（独立子目录，便于卸载时整组清理）</summary>
    public static string StartMenuLnkPath
    {
        get
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);
            return Path.Combine(dir, $"{AppName}.lnk");
        }
    }

    /// <summary>创建 .lnk 快捷方式指向 targetExe（Shell32 IShellLink + IPersistFile）</summary>
    public static void CreateShortcut(string lnkPath, string targetExe)
    {
        var dir = Path.GetDirectoryName(lnkPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var link = (IShellLinkW)new CShellLink();
        try
        {
            link.SetPath(targetExe);
            var workDir = Path.GetDirectoryName(targetExe);
            if (!string.IsNullOrEmpty(workDir))
                link.SetWorkingDirectory(workDir);
            link.SetIconLocation(targetExe, 0);

            ((IPersistFile)link).Save(lnkPath, true);
        }
        finally
        {
            Marshal.FinalReleaseComObject(link);
        }
    }

    public static void CreateDesktopShortcut(string targetExe) => CreateShortcut(DesktopLnkPath, targetExe);

    public static void CreateStartMenuShortcut(string targetExe) => CreateShortcut(StartMenuLnkPath, targetExe);

    /// <summary>
    /// 固定到任务栏：先确保开始菜单快捷方式存在，再通过 Shell 的 taskbarpin 动词固定。
    /// 仅 Windows 10 执行；Windows 11 已禁止程序化固定，且该动词会退化为“打开程序”，
    /// 会导致安装过程中主程序被意外启动，因此直接跳过。
    /// </summary>
    public static bool PinToTaskbar(string targetExe)
    {
        if (Environment.OSVersion.Version.Build >= 22000)
            return false;

        try
        {
            var lnk = StartMenuLnkPath;
            CreateShortcut(lnk, targetExe);

            var info = new SHELLEXECUTEINFO
            {
                cbSize = Marshal.SizeOf<SHELLEXECUTEINFO>(),
                fMask = SEE_MASK_INVOKEIDLIST | SEE_MASK_FLAG_NO_UI,
                lpVerb = "taskbarpin",
                lpFile = lnk,
                nShow = SW_SHOWNORMAL
            };
            return ShellExecuteEx(ref info);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>移除快捷方式。开始菜单连同空目录一并清理。</summary>
    public static void RemoveShortcuts()
    {
        TryDeleteFile(DesktopLnkPath);
        TryDeleteFile(StartMenuLnkPath);

        try
        {
            var dir = Path.GetDirectoryName(StartMenuLnkPath);
            if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
            {
                var parent = Path.GetDirectoryName(dir);
                if (parent != null && Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
                    Directory.Delete(parent, recursive: false);
            }
        }
        catch (Exception)
        {
            // 忽略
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
    // ShellExecuteEx（固定到任务栏，AOT 兼容静态互操作）
    // ═══════════════════════════════════════════════════════════════

    private const uint SEE_MASK_INVOKEIDLIST = 0x0000000C;
    private const uint SEE_MASK_FLAG_NO_UI = 0x00000400;
    private const int SW_SHOWNORMAL = 1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHELLEXECUTEINFO
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpVerb;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpFile;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpParameters;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpDirectory;
        public int nShow;
        public IntPtr hInstApp;
        public IntPtr lpIDList;
        [MarshalAs(UnmanagedType.LPWStr)] public string? lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr hProcess;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShellExecuteEx(ref SHELLEXECUTEINFO lpExecInfo);

    // ═══════════════════════════════════════════════════════════════
    // Shell32 COM 互操作定义（静态 COM，AOT 兼容）
    // ═══════════════════════════════════════════════════════════════

    [ComImport]
    [Guid("000214F9-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
        void GetIDList(out IntPtr ppidl);
        void SetIDList(IntPtr pidl);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
        void GetHotkey(out ushort pwHotkey);
        void SetHotkey(ushort wHotkey);
        void GetShowCmd(out int piShowCmd);
        void SetShowCmd(int iShowCmd);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
        void Resolve(IntPtr hwnd, uint fFlags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
    }

    [ComImport]
    [Guid("00021401-0000-0000-C000-000000000046")]
    private class CShellLink
    {
    }

    [ComImport]
    [Guid("0000010B-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPersistFile
    {
        void GetClassID(out Guid pClassID);
        [PreserveSig]
        int IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, uint dwMode);
        void Save([MarshalAs(UnmanagedType.LPWStr)] string pszFileName, [MarshalAs(UnmanagedType.Bool)] bool fRemember);
        void SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string pszFileName);
        void GetCurFile([Out, MarshalAs(UnmanagedType.LPWStr)] out string ppszFileName);
    }
}