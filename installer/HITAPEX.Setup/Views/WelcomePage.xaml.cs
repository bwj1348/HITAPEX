using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using HITAPEX.Setup.Models;
using HITAPEX.Setup.Services;
using Installer.Core;

namespace HITAPEX.Setup.Views;

public partial class WelcomePage : UserControl, IWizardPage
{
    private readonly InstallContext _ctx;

    /// <summary>用户点击"立即安装"</summary>
    public event Action? InstallRequested;

    /// <summary>用户点击"自定义设置"（展开/收起交给宿主窗口在下方追加面板）</summary>
    public event Action? CustomizeToggleRequested;

    public WelcomePage(InstallContext ctx)
    {
        InitializeComponent();
        _ctx = ctx;

        Loaded += (_, _) => _ = LoadVersionAsync();
    }

    public bool CanGoNext => AgreeCheck.IsChecked == true;

    event Action? IWizardPage.StateChanged { add { } remove { } }

    public void OnEntered()
    {
        // 无副作用
    }

    /// <summary>同步"自定义设置"按钮箭头状态（由宿主展开/收起后调用）</summary>
    public void SetCustomizeExpanded(bool expanded)
    {
        CustomizeToggle.IsChecked = expanded;

        if (CustomizeToggle.Template.FindName("ArrowRotate", CustomizeToggle) is RotateTransform rotate)
        {
            // 从当前角度继续旋转（展开 0°→180°、收起 180°→0°），避免清除动画导致瞬间归位
            var from = rotate.Angle;
            rotate.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(from, expanded ? 180 : 0, TimeSpan.FromMilliseconds(260))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
        }
    }

    private async Task LoadVersionAsync()
    {
        try
        {
            using var package = PayloadReader.OpenPackage();
            if (package == null) return;
            var version = await Task.Run(() => VersionReader.ReadVersion(package));
            if (!string.IsNullOrEmpty(version))
                _ctx.Version = version;
        }
        catch (Exception)
        {
        }
    }

    private void InstallBtn_Click(object sender, RoutedEventArgs e)
    {
        // 未勾选用户协议：抖动勾选框提醒，不进入安装
        if (!CanGoNext)
        {
            ShakeCheckBox(AgreeCheck);
            return;
        }

        InstallRequested?.Invoke();
    }

    /// <summary>水平抖动协议勾选框图标（与登录页协议勾选抖动动画一致）</summary>
    private void ShakeCheckBox(CheckBox checkBox)
    {
        // 只抖动勾选图标本身，右侧文案保持不动
        if (checkBox.Template.FindName("CheckBoxIcon", checkBox) is not FrameworkElement icon)
            return;

        var transform = icon.RenderTransform as TranslateTransform;
        if (transform == null)
        {
            transform = new TranslateTransform();
            icon.RenderTransform = transform;
        }

        // 停止上一次抖动动画
        transform.BeginAnimation(TranslateTransform.XProperty, null);

        var anim = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(500) };
        anim.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(-10, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(80))));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(10, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(160))));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(-8, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(240))));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(8, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(320))));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(-4, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(400))));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(480))));
        transform.BeginAnimation(TranslateTransform.XProperty, anim);
    }

    private void CustomizeToggle_Click(object sender, RoutedEventArgs e)
    {
        // 由宿主决定展开/收起（窗口下方追加内容），这里只转发并同步按钮状态规避事件循环
        CustomizeToggleRequested?.Invoke();
    }

    private void TermsLink_Click(object sender, RoutedEventArgs e) => ShowAgreementDialog(showPrivacy: false);

    private void PrivacyLink_Click(object sender, RoutedEventArgs e) => ShowAgreementDialog(showPrivacy: true);

    /// <summary>显示协议与隐私弹窗（模态，居中于安装向导）</summary>
    private void ShowAgreementDialog(bool showPrivacy)
    {
        var dialog = new AgreementDialogWindow(showPrivacy);
        if (Window.GetWindow(this) is { } owner)
            dialog.Owner = owner;
        dialog.ShowDialog();
    }
}