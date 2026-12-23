using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using HITAPEX.Services;

namespace HITAPEX.Views;

/// <summary>
/// 协议与隐私弹窗：用户协议 / 隐私政策两个选项卡，内容读取内嵌的授权协议与隐私政策文本。
/// 与安装向导中的同名弹窗保持一致，480×620 无边框窗口，模态显示在主窗口上方。
/// </summary>
public partial class AgreementDialogWindow : Window
{
    private bool _ready;
    private string _termsText = string.Empty;
    private string _privacyText = string.Empty;

    private const double DesignWidth = 480;
    private const double DesignHeight = 620;

    public AgreementDialogWindow(bool showPrivacy)
    {
        InitializeComponent();
        LoadTexts();

        _ready = true;
        if (showPrivacy) PrivacyTab.IsChecked = true;
        else TermsTab.IsChecked = true;
        UpdateContent();

        // 与小屏/高分缩放下的主窗口保持一致：整窗等比缩放到工作区内
        Loaded += (_, _) =>
        {
            ContentScroll.ScrollToTop();
            ApplyAutoScale();
        };
    }

    private void ApplyAutoScale()
    {
        if (RootLayout == null) return;

        const double margin = 20;
        var work = MainWindow.GetMonitorWorkAreaDips(this);
        if (work.Width <= 0 || work.Height <= 0) return;

        var scale = Math.Min((work.Width - margin * 2) / DesignWidth,
                             (work.Height - margin * 2) / DesignHeight);
        scale = Math.Min(1.0, Math.Max(0.1, scale));
        if (scale >= 0.999) return;

        RootLayout.LayoutTransform = new ScaleTransform(scale, scale);
        Width = DesignWidth * scale;
        Height = DesignHeight * scale;
        Left = work.Left + (work.Width - Width) / 2;
        Top = work.Top + (work.Height - Height) / 2;
    }

    private void LoadTexts()
    {
        var suffix = string.Equals(LocalizationService.Instance.CurrentLanguage, "en-US", StringComparison.OrdinalIgnoreCase)
            ? "en-US"
            : "zh-CN";
        _termsText = ReadEmbedded($"License.{suffix}.txt");
        _privacyText = ReadEmbedded($"Privacy.{suffix}.txt");
    }

    private static string ReadEmbedded(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
        if (stream == null) return string.Empty;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (_ready) UpdateContent();
    }

    private void UpdateContent()
    {
        ContentText.Text = PrivacyTab.IsChecked == true ? _privacyText : _termsText;
        ContentScroll.ScrollToTop();
    }

    private void Confirm_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
    }

    /// <summary>空白区域拖动窗口（按钮、滚动条除外）</summary>
    private void RootLayout_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 1 || e.LeftButton != MouseButtonState.Pressed) return;
        if (IsInteractiveElement(e.OriginalSource as DependencyObject)) return;

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // 鼠标已释放等极端情况，忽略
        }
    }

    private static bool IsInteractiveElement(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is System.Windows.Controls.Primitives.ButtonBase
                or System.Windows.Controls.Primitives.ScrollBar)
            {
                return true;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }
}
