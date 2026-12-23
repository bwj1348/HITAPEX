namespace Installer.Core.Models;

/// <summary>
/// 安装选项：目标目录与组件选择结果。
/// </summary>
public sealed class InstallOptions
{
    public string TargetDir { get; set; } = string.Empty;

    /// <summary>是否创建桌面快捷方式</summary>
    public bool DesktopShortcut { get; set; }

    /// <summary>是否创建开始菜单快捷方式</summary>
    public bool StartMenuShortcut { get; set; }

    /// <summary>是否注册开机自启动（HKCU Run）</summary>
    public bool AutoStart { get; set; }
}