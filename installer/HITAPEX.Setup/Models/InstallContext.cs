using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using HITAPEX.Setup.Services;

namespace HITAPEX.Setup.Models;

/// <summary>
/// 安装向导唯一数据源：目标目录、组件选择、语言、版本、安装进度与结果。
/// 全部页面共享同一实例（DataContext），语言切换通过 SetLanguage 全局刷新。
/// </summary>
public sealed class InstallContext : INotifyPropertyChanged
{
    /// <summary>默认安装目录：Program Files\HITAPEX</summary>
    public static string DefaultTargetDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "HITAPEX");

    private string _targetDir = DefaultTargetDir;
    private bool _desktopShortcut = true;
    private bool _taskbarShortcut = true;
    private bool _autoStart = true;
    private string _language = "zh-CN";
    private string _version = "1.0.0";
    private double _progressPct;
    private string _progressFile = string.Empty;

    /// <summary>目标安装目录</summary>
    public string TargetDir
    {
        get => _targetDir;
        set => SetProperty(ref _targetDir, value);
    }

    /// <summary>创建桌面快捷方式</summary>
    public bool DesktopShortcut
    {
        get => _desktopShortcut;
        set => SetProperty(ref _desktopShortcut, value);
    }

    /// <summary>固定到任务栏</summary>
    public bool TaskbarShortcut
    {
        get => _taskbarShortcut;
        set => SetProperty(ref _taskbarShortcut, value);
    }

    /// <summary>注册开机自启动</summary>
    public bool AutoStart
    {
        get => _autoStart;
        set => SetProperty(ref _autoStart, value);
    }

    /// <summary>当前语言（zh-CN / en-US）</summary>
    public string Language
    {
        get => _language;
        private set => SetProperty(ref _language, value);
    }

    /// <summary>安装包主程序版本（欢迎页展示）</summary>
    public string Version
    {
        get => _version;
        set => SetProperty(ref _version, value);
    }

    /// <summary>安装总进度（0~100）</summary>
    public double ProgressPct
    {
        get => _progressPct;
        set => SetProperty(ref _progressPct, value);
    }

    /// <summary>正在安装的文件（zip 相对路径）</summary>
    public string ProgressFile
    {
        get => _progressFile;
        set => SetProperty(ref _progressFile, value);
    }

    /// <summary>目标目录是否为升级场景（存在旧版 HITAPEX.exe）</summary>
    public bool IsUpgrade { get; set; }

    /// <summary>安装取消令牌（Progress 页取消时触发）</summary>
    public System.Threading.CancellationTokenSource? Cancellation { get; set; }

    /// <summary>
    /// 切换语言：同步本地化服务并使所有 {lex:Loc} 绑定即时刷新。
    /// </summary>
    public void SetLanguage(string culture)
    {
        if (_language == culture)
            return;

        Language = culture;
        LocalizationService.Instance.SetLanguage(culture);
    }

    // ═══════════════════════════════════════════════════════════════
    // INotifyPropertyChanged
    // ═══════════════════════════════════════════════════════════════

    public event PropertyChangedEventHandler? PropertyChanged;

    private void SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}