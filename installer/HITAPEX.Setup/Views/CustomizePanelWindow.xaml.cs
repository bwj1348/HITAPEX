using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using HITAPEX.Setup.Models;
using HITAPEX.Setup.Services;
using Installer.Core;

namespace HITAPEX.Setup.Views;

/// <summary>
/// 自定义设置面板：以独立无边框子窗口贴在主窗口正下方弹出。
/// 主窗口高度/内容保持不动，仅屏幕下方多出一块面板区域。
/// </summary>
public partial class CustomizePanelWindow : Window
{
    private readonly InstallContext _ctx;
    private long _requiredBytes = -1;

    /// <summary>面板收起请求（宿主同步按钮箭头状态）</summary>
    public event Action? CollapseRequested;

    /// <summary>当前自定义路径是否合法</summary>
    public bool PathOk { get; private set; }

    public CustomizePanelWindow(InstallContext ctx)
    {
        InitializeComponent();
        _ctx = ctx;
        DataContext = _ctx;

        // 检测本机已有安装：默认复用原安装目录，避免意外产生第二份
        try
        {
            var installedDir = RegistryHelper.ReadInstalledDir();
            if (!string.IsNullOrWhiteSpace(installedDir) && PathValidator.IsExistingInstall(installedDir))
            {
                _ctx.TargetDir = installedDir;
            }
        }
        catch (Exception)
        {
            // 注册表不可读等异常：保持默认路径
        }

        CustomPathBox.TextChanged += (_, _) => ValidateCustomPath();
        Loaded += (_, _) => ValidateCustomPath();

        // 面板未展开时 Loaded 不会触发，构造时先校验一次，
        // 保证 PathOk 与错误提示在默认路径下也是准确的（P0-6）
        ValidateCustomPath();
    }

    /// <summary>展开区设计高度（与宽 664 配套）</summary>
    private const double DesignHeight = 172;

    private double _scale = 1.0;

    /// <summary>计算面板真实展开高度（含缩放后的 DIP 高度，用于宿主定位/高度动画）</summary>
    public double MeasurePanelHeight() => DesignHeight * _scale;

    /// <summary>面板内容跟随主窗缩放因子，保证两窗视觉尺寸一致</summary>
    public void ApplyScale(double scale)
    {
        _scale = scale > 0 ? scale : 1.0;
        if (Math.Abs(_scale - 1.0) < 0.001)
        {
            RootBorder.LayoutTransform = null;
            return;
        }
        RootBorder.LayoutTransform = new ScaleTransform(_scale, _scale);
    }

    private void ValidateCustomPath()
    {
        var raw = CustomPathBox.Text.Trim();
        // 构造时绑定可能尚未把 TargetDir 写入文本框，空值回退到上下文中的目标目录
        if (raw.Length == 0)
            raw = _ctx.TargetDir?.Trim() ?? string.Empty;
        if (_requiredBytes < 0)
        {
            try
            {
                using var package = PayloadReader.OpenPackage();
                _requiredBytes = package == null ? 0 : FileInstaller.GetTotalBytes(package) ?? 0;
            }
            catch (Exception)
            {
                _requiredBytes = 0;
            }
        }

        var result = PathValidator.Validate(raw, _requiredBytes);
        PathOk = result.IsValid;
        CustomPathError.Text = result.IsValid
            ? string.Empty
            : LocalizationService.Instance.Format(result.ErrorKey ?? string.Empty, result.ErrorArg);
        CustomPathError.Visibility = result.IsValid ? Visibility.Collapsed : Visibility.Visible;
        CustomSpaceInfo.Visibility = result.IsValid ? Visibility.Visible : Visibility.Collapsed;

        if (result.IsValid && raw.Length > 0)
        {
            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(raw)) ?? raw);
                if (drive.IsReady)
                    CustomSpaceInfo.Text = LocalizationService.Instance.Format(
                        "Setup.SpaceInfo", FormatBytes(_requiredBytes), FormatBytes(drive.AvailableFreeSpace));
                else
                    CustomSpaceInfo.Text = string.Empty;
            }
            catch (Exception)
            {
                CustomSpaceInfo.Text = string.Empty;
            }
        }
        else
        {
            CustomSpaceInfo.Text = _requiredBytes > 0
                ? LocalizationService.Instance.Format("Setup.SpaceInfo", FormatBytes(_requiredBytes), FormatBytes(0))
                : string.Empty;
        }
    }

    private static string FormatBytes(long bytes)
    {
        const double kb = 1024, mb = kb * 1024, gb = mb * 1024;
        return bytes >= gb
            ? $"{bytes / gb:F1}GB"
            : bytes >= mb
                ? $"{bytes / mb:F0}MB"
                : $"{Math.Max(0, bytes) / kb:F0}KB";
    }

    private void CustomBrowse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = LocalizationService.Instance["Setup.BrowseTitle"],
            Multiselect = false,
            InitialDirectory = Directory.Exists(_ctx.TargetDir)
                ? _ctx.TargetDir
                : Path.GetPathRoot(_ctx.TargetDir)
        };
        if (dialog.ShowDialog(this) == true)
            CustomPathBox.Text = dialog.FolderName.TrimEnd('\\', '/');
    }

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CollapseRequested?.Invoke();
        }
    }
}