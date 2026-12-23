using System;
using System.Diagnostics;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using HITAPEX.Services;

namespace HITAPEX.Views;

/// <summary>
/// 登录/注册弹窗，支持登录和注册两个面板切换。
/// </summary>
public partial class LoginPopup : UserControl
{
    /// <summary>
    /// 忘记密码流程中身份确认（verify-stepup）签发的 step-up JWT（5 分钟有效）。
    /// 只用于下一步 reset-password，不是登录凭证；用后即弃。
    /// </summary>
    private string? _stepupJwt;

    /// <summary>换绑邮箱第一屏校验通过的当前密码，用于第二屏发码（服务端发码时强制校验）。</summary>
    private string? _rebindPassword;

    /// <summary>邮箱格式校验正则。</summary>
    private static readonly Regex s_emailRegex = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

    public LoginPopup()
    {
        InitializeComponent();
    }

    public void Show()
    {
        Visibility = Visibility.Visible;
        SwitchToLoginPanel();
    }

    public void Hide()
    {
        Visibility = Visibility.Collapsed;
    }

    // ════════════════════════════════════════════════════════════════
    // 面板切换
    // ════════════════════════════════════════════════════════════════

    private void SwitchToLoginPanel()
    {
        ResetLoginInputs();
        LoginFormPanel.Visibility = Visibility.Visible;
        RegisterFormPanel.Visibility = Visibility.Collapsed;
        ForgotPasswordFormPanel.Visibility = Visibility.Collapsed;
        ChangePasswordFormPanel.Visibility = Visibility.Collapsed;
        ChangePasswordSuccessPanel.Visibility = Visibility.Collapsed;
        RebindEmailVerifyPanel.Visibility = Visibility.Collapsed;
        RebindEmailStep2Panel.Visibility = Visibility.Collapsed;
        RebindEmailSuccessPanel.Visibility = Visibility.Collapsed;
    }

    private void SwitchToRegisterPanel()
    {
        ResetRegisterInputs();
        LoginFormPanel.Visibility = Visibility.Collapsed;
        RegisterFormPanel.Visibility = Visibility.Visible;
        ForgotPasswordFormPanel.Visibility = Visibility.Collapsed;
        ChangePasswordFormPanel.Visibility = Visibility.Collapsed;
        ChangePasswordSuccessPanel.Visibility = Visibility.Collapsed;
        RebindEmailVerifyPanel.Visibility = Visibility.Collapsed;
        RebindEmailStep2Panel.Visibility = Visibility.Collapsed;
        RebindEmailSuccessPanel.Visibility = Visibility.Collapsed;
    }

    private void SwitchToForgotPasswordPanel()
    {
        ResetForgotPasswordInputs();
        LoginFormPanel.Visibility = Visibility.Collapsed;
        RegisterFormPanel.Visibility = Visibility.Collapsed;
        ForgotPasswordFormPanel.Visibility = Visibility.Visible;
        ChangePasswordFormPanel.Visibility = Visibility.Collapsed;
        ChangePasswordSuccessPanel.Visibility = Visibility.Collapsed;
        RebindEmailVerifyPanel.Visibility = Visibility.Collapsed;
        RebindEmailStep2Panel.Visibility = Visibility.Collapsed;
        RebindEmailSuccessPanel.Visibility = Visibility.Collapsed;
        ForgotPasswordStep1Panel.Visibility = Visibility.Visible;
        ForgotPasswordStep2Panel.Visibility = Visibility.Collapsed;
        ForgotPasswordStep3Panel.Visibility = Visibility.Collapsed;
        // 重新开始流程（或 step-up 失效回退），作废旧的身份确认凭证
        _stepupJwt = null;
    }

    /// <summary>打开弹窗并显示「修改密码」表单（供账户设置页调用）。</summary>
    public void ShowChangePassword()
    {
        Visibility = Visibility.Visible;
        ResetChangePasswordInputs();
        LoginFormPanel.Visibility = Visibility.Collapsed;
        RegisterFormPanel.Visibility = Visibility.Collapsed;
        ForgotPasswordFormPanel.Visibility = Visibility.Collapsed;
        RebindEmailVerifyPanel.Visibility = Visibility.Collapsed;
        RebindEmailStep2Panel.Visibility = Visibility.Collapsed;
        RebindEmailSuccessPanel.Visibility = Visibility.Collapsed;
        ChangePasswordSuccessPanel.Visibility = Visibility.Collapsed;
        ChangePasswordFormPanel.Visibility = Visibility.Visible;
    }

    /// <summary>打开弹窗并显示「邮箱换绑」表单（供账户设置页调用）。</summary>
    public void ShowRebindEmail()
    {
        Visibility = Visibility.Visible;
        ResetRebindEmailInputs();
        LoginFormPanel.Visibility = Visibility.Collapsed;
        RegisterFormPanel.Visibility = Visibility.Collapsed;
        ForgotPasswordFormPanel.Visibility = Visibility.Collapsed;
        ChangePasswordFormPanel.Visibility = Visibility.Collapsed;
        ChangePasswordSuccessPanel.Visibility = Visibility.Collapsed;
        RebindEmailVerifyPanel.Visibility = Visibility.Visible;
        RebindEmailStep2Panel.Visibility = Visibility.Collapsed;
        RebindEmailSuccessPanel.Visibility = Visibility.Collapsed;
    }

    /// <summary>重置「修改密码」表单：清空三个密码框并还原水印 / 明文浮层 / 眼睛图标。</summary>
    private void ResetChangePasswordInputs()
    {
        ClearAllErrors();
        ResetPasswordBoxState(ChangeCurrentPasswordBox, ChangeCurrentPasswordPlaceholder, ChangeCurrentPasswordEyeBtn, "overlay_ChangeCurrentPassword");
        ResetPasswordBoxState(ChangeNewPasswordBox, ChangeNewPasswordPlaceholder, ChangeNewPasswordEyeBtn, "overlay_ChangeNewPassword");
        ResetPasswordBoxState(ChangeConfirmPasswordBox, ChangeConfirmPasswordPlaceholder, ChangeConfirmPasswordEyeBtn, "overlay_ChangeConfirmPassword");
    }

    /// <summary>重置「邮箱换绑」表单：清空密码框并恢复两个输入框的占位水印。</summary>
    private void ResetRebindEmailInputs()
    {
        ClearAllErrors();
        _rebindPassword = null;
        ResetPasswordBoxState(RebindVerifyPasswordBox, RebindVerifyPasswordPlaceholder, RebindVerifyPasswordEyeBtn, "overlay_RebindVerifyPassword");
        RebindEmailTextBox.Text = LocalizationService.Instance["Login.NewEmailPlaceholder"];
        RebindEmailTextBox.Foreground = new SolidColorBrush(Color.FromArgb(0x99, 238, 238, 238));
        RebindCodeTextBox.Text = LocalizationService.Instance["Settings.VerificationCodePlaceholder"];
        RebindCodeTextBox.Foreground = new SolidColorBrush(Color.FromArgb(0x99, 238, 238, 238));
    }

    private void SwitchToForgotPassword_Click(object sender, RoutedEventArgs e) => SwitchToForgotPasswordPanel();

    private void SwitchToRegister_Click(object sender, RoutedEventArgs e) => SwitchToRegisterPanel();

    private void SwitchToLogin_Click(object sender, RoutedEventArgs e) => SwitchToLoginPanel();

    private void ResetLoginInputs()
    {
        ClearAllErrors();
        LoginEmailTextBox.Text = LocalizationService.Instance["Login.EmailPlaceholder"];
        LoginEmailTextBox.Foreground = new SolidColorBrush(Color.FromArgb(0x99, 238, 238, 238));
        LoginPasswordBox.Password = string.Empty;
        LoginPasswordPlaceholder.Visibility = Visibility.Visible;
        AgreementCheckBox.IsChecked = false;
    }

    private void ResetRegisterInputs()
    {
        ClearAllErrors();
        ResetRegisterTextBox(RegisterEmailTextBox, "Login.EmailPlaceholder");
        ResetRegisterTextBox(RegisterUsernameTextBox, "Login.UsernamePlaceholder");
        ResetRegisterTextBox(RegisterVerificationCodeTextBox, "Settings.VerificationCodePlaceholder");
        RegisterPasswordBox.Password = string.Empty;
        RegisterPasswordPlaceholder.Visibility = Visibility.Visible;
        RegisterConfirmPasswordBox.Password = string.Empty;
        RegisterConfirmPasswordPlaceholder.Visibility = Visibility.Visible;
        RegisterAgreementCheckBox.IsChecked = false;
    }

    private void ResetForgotPasswordInputs()
    {
        ClearAllErrors();

        // 邮箱 / 验证码：恢复占位水印
        ForgotPasswordEmailTextBox.Text = LocalizationService.Instance["Login.EmailPlaceholder"];
        ForgotPasswordEmailTextBox.Foreground = new SolidColorBrush(Color.FromArgb(0x99, 238, 238, 238));
        ForgotPasswordVerificationCodeTextBox.Text = LocalizationService.Instance["Settings.VerificationCodePlaceholder"];
        ForgotPasswordVerificationCodeTextBox.Foreground = new SolidColorBrush(Color.FromArgb(0x99, 238, 238, 238));

        // 新密码 / 确认新密码：清空并显示水印，同时还原明文浮层与眼睛图标
        ResetPasswordBoxState(ForgotNewPasswordBox, ForgotNewPasswordPlaceholder, ForgotNewPasswordEyeBtn, "overlay_ForgotNewPassword");
        ResetPasswordBoxState(ForgotConfirmNewPasswordBox, ForgotConfirmNewPasswordPlaceholder, ForgotConfirmNewPasswordEyeBtn, "overlay_ForgotConfirmNewPassword");
    }

    /// <summary>重置密码框到初始状态：清空密码、移除明文浮层、还原眼睛图标、显示占位水印。</summary>
    private void ResetPasswordBoxState(PasswordBox pb, TextBlock placeholder, Button eyeBtn, string overlayTag)
    {
        pb.Password = string.Empty;
        RemoveOverlayTextBox(pb, overlayTag);
        pb.Visibility = Visibility.Visible;
        if (eyeBtn != null) ResetEyeIcon(eyeBtn);
        placeholder.Visibility = Visibility.Visible;
    }

    // ════════════════════════════════════════════════════════════════
    // 弹窗关闭
    // ════════════════════════════════════════════════════════════════

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Hide();

    private void Overlay_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.OriginalSource is Grid grid && grid.Background != null)
            Hide();
    }

    // ════════════════════════════════════════════════════════════════
    // 登录表单 — 邮箱 placeholder
    // ════════════════════════════════════════════════════════════════

    private void LoginEmailTextBox_GotFocus(object sender, RoutedEventArgs e)
    {
        if (LoginEmailTextBox.Text == LocalizationService.Instance["Login.EmailPlaceholder"])
        {
            LoginEmailTextBox.Text = string.Empty;
            LoginEmailTextBox.Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238));
        }
    }

    private void LoginEmailTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (IsErrorVisible(LoginEmailTextBox)) return;
        if (string.IsNullOrWhiteSpace(LoginEmailTextBox.Text))
        {
            LoginEmailTextBox.Foreground = new SolidColorBrush(Color.FromArgb(0x99, 238, 238, 238));
            LoginEmailTextBox.Text = LocalizationService.Instance["Login.EmailPlaceholder"];
        }
    }

    private void ClearLoginInput_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string name && name == "LoginEmailTextBox")
        {
            LoginEmailTextBox.Text = string.Empty;
            LoginEmailTextBox.Focus();
        }
    }

    // ════════════════════════════════════════════════════════════════
    // 登录表单 — 密码 placeholder
    // ════════════════════════════════════════════════════════════════

    private void LoginPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        LoginPasswordPlaceholder.Visibility = string.IsNullOrEmpty(LoginPasswordBox.Password)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LoginPasswordBox_GotFocus(object sender, RoutedEventArgs e)
        => LoginPasswordPlaceholder.Visibility = Visibility.Collapsed;

    private void LoginPasswordBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(LoginPasswordBox.Password))
            LoginPasswordPlaceholder.Visibility = Visibility.Visible;
    }

    private void ClearLoginPassword_Click(object sender, RoutedEventArgs e)
    {
        LoginPasswordBox.Password = string.Empty;
        LoginPasswordBox.Focus();
        RemoveOverlayTextBox(LoginPasswordBox, "overlay_LoginPassword");
        LoginPasswordBox.Visibility = Visibility.Visible;
        ResetEyeIcon(LoginPasswordEyeBtn);
        LoginPasswordPlaceholder.Visibility = Visibility.Collapsed;
    }

    private void ToggleLoginPasswordVisibility_Click(object sender, RoutedEventArgs e)
    {
        TogglePasswordVisibilityInner(LoginPasswordEyeBtn, LoginPasswordBox, LoginPasswordPlaceholder, "overlay_LoginPassword");
    }

    // ════════════════════════════════════════════════════════════════
    // 注册表单 — TextBox placeholder（通用）
    // ════════════════════════════════════════════════════════════════

    private void ResetRegisterTextBox(TextBox tb, string placeholderKey)
    {
        tb.Text = LocalizationService.Instance[placeholderKey];
        tb.Foreground = new SolidColorBrush(Color.FromArgb(0x99, 238, 238, 238));
    }

    private void RegisterInput_GotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox tb) return;
        string? placeholderKey = tb.Name switch
        {
            "RegisterEmailTextBox" => "Login.EmailPlaceholder",
            "RegisterUsernameTextBox" => "Login.UsernamePlaceholder",
            "RegisterVerificationCodeTextBox" => "Settings.VerificationCodePlaceholder",
            _ => null
        };
        if (placeholderKey != null && tb.Text == LocalizationService.Instance[placeholderKey])
        {
            tb.Text = string.Empty;
            tb.Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238));
        }
    }

    private void RegisterInput_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox tb) return;
        if (IsErrorVisible(tb)) return;
        string? placeholderKey = tb.Name switch
        {
            "RegisterEmailTextBox" => "Login.EmailPlaceholder",
            "RegisterUsernameTextBox" => "Login.UsernamePlaceholder",
            "RegisterVerificationCodeTextBox" => "Settings.VerificationCodePlaceholder",
            _ => null
        };
        if (placeholderKey != null && string.IsNullOrWhiteSpace(tb.Text))
        {
            tb.Foreground = new SolidColorBrush(Color.FromArgb(0x99, 238, 238, 238));
            tb.Text = LocalizationService.Instance[placeholderKey];
        }
    }

    private void ClearRegisterInput_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string name)
        {
            var element = FindName(name);
            if (element is TextBox tb)
            {
                tb.Text = string.Empty;
                tb.Focus();
            }
        }
    }

    // ════════════════════════════════════════════════════════════════
    // 注册表单 — 密码
    // ════════════════════════════════════════════════════════════════

    private void RegisterPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        RegisterPasswordPlaceholder.Visibility = string.IsNullOrEmpty(RegisterPasswordBox.Password)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RegisterPasswordBox_GotFocus(object sender, RoutedEventArgs e)
        => RegisterPasswordPlaceholder.Visibility = Visibility.Collapsed;

    private void RegisterPasswordBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(RegisterPasswordBox.Password))
            RegisterPasswordPlaceholder.Visibility = Visibility.Visible;
    }

    private void ClearRegisterPassword_Click(object sender, RoutedEventArgs e)
    {
        RegisterPasswordBox.Password = string.Empty;
        RegisterPasswordBox.Focus();
        RemoveOverlayTextBox(RegisterPasswordBox, "overlay_RegisterPassword");
        RegisterPasswordBox.Visibility = Visibility.Visible;
        ResetEyeIcon(RegisterPasswordEyeBtn);
        RegisterPasswordPlaceholder.Visibility = Visibility.Collapsed;
    }

    private void ToggleRegisterPasswordVisibility_Click(object sender, RoutedEventArgs e)
    {
        TogglePasswordVisibilityInner(RegisterPasswordEyeBtn, RegisterPasswordBox, RegisterPasswordPlaceholder, "overlay_RegisterPassword");
    }

    // ════════════════════════════════════════════════════════════════
    // 注册表单 — 确认密码
    // ════════════════════════════════════════════════════════════════

    private void RegisterConfirmPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        RegisterConfirmPasswordPlaceholder.Visibility = string.IsNullOrEmpty(RegisterConfirmPasswordBox.Password)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RegisterConfirmPasswordBox_GotFocus(object sender, RoutedEventArgs e)
        => RegisterConfirmPasswordPlaceholder.Visibility = Visibility.Collapsed;

    private void RegisterConfirmPasswordBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(RegisterConfirmPasswordBox.Password))
            RegisterConfirmPasswordPlaceholder.Visibility = Visibility.Visible;
    }

    private void ClearRegisterConfirmPassword_Click(object sender, RoutedEventArgs e)
    {
        RegisterConfirmPasswordBox.Password = string.Empty;
        RegisterConfirmPasswordBox.Focus();
        RemoveOverlayTextBox(RegisterConfirmPasswordBox, "overlay_RegisterConfirmPassword");
        RegisterConfirmPasswordBox.Visibility = Visibility.Visible;
        RegisterConfirmPasswordPlaceholder.Visibility = Visibility.Collapsed;
    }

    private void ToggleRegisterConfirmPasswordVisibility_Click(object sender, RoutedEventArgs e)
    {
        TogglePasswordVisibilityInner(RegisterConfirmPasswordEyeBtn, RegisterConfirmPasswordBox, RegisterConfirmPasswordPlaceholder, "overlay_RegisterConfirmPassword");
    }

    // ════════════════════════════════════════════════════════════════
    // 密码可见性切换（通用）
    // ════════════════════════════════════════════════════════════════

    private void TogglePasswordVisibilityInner(Button? eyeBtn, PasswordBox pwdBox, TextBlock placeholder, string overlayTag)
    {
        Path? eyeClosed = null, eyeOpen = null;
        if (eyeBtn != null)
        {
            eyeClosed = eyeBtn.Template?.FindName("EyeClosed", eyeBtn) as Path;
            eyeOpen = eyeBtn.Template?.FindName("EyeOpen", eyeBtn) as Path;
        }

        bool currentlyHidden = eyeClosed == null || eyeClosed.Visibility == Visibility.Visible;

        if (currentlyHidden)
        {
            if (eyeClosed != null) eyeClosed.Visibility = Visibility.Collapsed;
            if (eyeOpen != null) eyeOpen.Visibility = Visibility.Visible;

            var parent = VisualTreeHelper.GetParent(pwdBox) as Panel;
            if (parent != null)
            {
                var overlay = new TextBox
                {
                    Text = pwdBox.Password,
                    Tag = overlayTag,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
                    CaretBrush = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
                    FontSize = 16,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(16, 0, 0, 0)
                };
                overlay.TextChanged += (_, _) => pwdBox.Password = overlay.Text;
                overlay.GotFocus += (_, _) => placeholder.Visibility = Visibility.Collapsed;
                overlay.LostFocus += (_, _) => { if (string.IsNullOrEmpty(overlay.Text)) placeholder.Visibility = Visibility.Visible; };
                Grid.SetColumn(overlay, 0);
                parent.Children.Add(overlay);
            }
            pwdBox.Visibility = Visibility.Collapsed;
        }
        else
        {
            if (eyeClosed != null) eyeClosed.Visibility = Visibility.Visible;
            if (eyeOpen != null) eyeOpen.Visibility = Visibility.Collapsed;

            pwdBox.Password = pwdBox.Password;
            pwdBox.Visibility = Visibility.Visible;
            RemoveOverlayTextBox(pwdBox, overlayTag);
        }

        placeholder.Visibility = string.IsNullOrEmpty(pwdBox.Password)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void RemoveOverlayTextBox(PasswordBox pwdBox, string overlayTag)
    {
        var parent = VisualTreeHelper.GetParent(pwdBox) as Panel;
        if (parent != null)
        {
            var overlays = parent.Children.OfType<TextBox>()
                .Where(tb => tb.Tag is string s && s == overlayTag).ToList();
            foreach (var ov in overlays)
                parent.Children.Remove(ov);
        }
    }

    private static void ResetEyeIcon(Button eyeBtn)
    {
        var eyeClosed = eyeBtn.Template?.FindName("EyeClosed", eyeBtn) as Path;
        var eyeOpen = eyeBtn.Template?.FindName("EyeOpen", eyeBtn) as Path;
        if (eyeClosed != null) eyeClosed.Visibility = Visibility.Visible;
        if (eyeOpen != null) eyeOpen.Visibility = Visibility.Collapsed;
    }

    // ════════════════════════════════════════════════════════════════
    // 输入框动态边框
    // ════════════════════════════════════════════════════════════════

    private void InputBorder_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is not Grid grid) return;
        var w = grid.ActualWidth;
        var h = grid.ActualHeight;
        if (w <= 0 || h <= 0) return;

        var geom = $"M{w:F3},5 H11 L5,11 V{h - 1:F3} H6.8 H{w - 6:F3} L{w:F3},{h - 7:F3} V5 Z";

        foreach (var child in grid.Children)
        {
            if (child is Path path)
            {
                path.Data = Geometry.Parse(geom);
                break;
            }
        }
    }

    // ════════════════════════════════════════════════════════════════
    // 输入框错误提示（警告图标 + 文本 + 输入框红色描边 / 底色）
    // ════════════════════════════════════════════════════════════════

    /// <summary>正常态输入框填充：#33EEEEEE。</summary>
    private static readonly Brush s_inputNormalFill =
        new SolidColorBrush(Color.FromArgb(0x33, 0xEE, 0xEE, 0xEE));

    /// <summary>错误态输入框填充：#33C60E0E（20% 不透明度）。</summary>
    private static readonly Brush s_inputErrorFill =
        new SolidColorBrush(Color.FromArgb(0x33, 0xC6, 0x0E, 0x0E));

    /// <summary>错误态输入框描边：#CCC60E0E（80% 不透明度）。</summary>
    private static readonly Brush s_inputErrorStroke =
        new SolidColorBrush(Color.FromArgb(0xCC, 0xC6, 0x0E, 0x0E));

    /// <summary>在文本框内显示错误提示：清空原文本，输入框转错误态，展示警告图标 + 错误文本。</summary>
    private void ShowTextError(TextBox tb, ContentControl overlay, string message)
    {
        tb.Text = string.Empty;
        overlay.Content = message;
        overlay.Visibility = Visibility.Visible;
        SetInputErrorState(tb, true);
    }

    /// <summary>
    /// 在密码框内显示错误提示：清空密码、隐藏水印、重置眼睛图标，
    /// 移除明文显示浮层，输入框转错误态，再展示警告图标 + 错误文本。
    /// </summary>
    private void ShowPasswordError(PasswordBox pb, TextBlock placeholder, Button? eyeBtn, ContentControl overlay, string message, string overlayTag)
    {
        pb.Password = string.Empty;
        if (placeholder != null) placeholder.Visibility = Visibility.Collapsed;
        if (eyeBtn != null) ResetEyeIcon(eyeBtn);
        RemoveOverlayTextBox(pb, overlayTag);
        pb.Visibility = Visibility.Visible;
        overlay.Content = message;
        overlay.Visibility = Visibility.Visible;
        SetInputErrorState(pb, true);
    }

    /// <summary>点击输入框（或其所在输入区域）时清除对应输入框的错误提示与错误态样式。</summary>
    private void Input_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is string overlayName &&
            FindName(overlayName) is ContentControl overlay)
        {
            overlay.Visibility = Visibility.Collapsed;
            SetInputErrorState(fe, false);
        }
    }

    /// <summary>清空所有表单的错误提示与错误态样式（面板切换时调用）。</summary>
    private void ClearAllErrors()
    {
        foreach (string name in new[]
        {
            "LoginEmailErrorOverlay", "LoginPasswordErrorOverlay",
            "RegisterEmailErrorOverlay", "RegisterUsernameErrorOverlay",
            "RegisterVerificationCodeErrorOverlay", "RegisterPasswordErrorOverlay",
            "RegisterConfirmPasswordErrorOverlay",
            "ForgotPasswordEmailErrorOverlay", "ForgotPasswordVerificationCodeErrorOverlay",
            "ForgotNewPasswordErrorOverlay", "ForgotConfirmNewPasswordErrorOverlay",
            "ChangeCurrentPasswordErrorOverlay", "ChangeNewPasswordErrorOverlay", "ChangeConfirmPasswordErrorOverlay",
            "RebindEmailErrorOverlay", "RebindCodeErrorOverlay", "RebindVerifyPasswordErrorOverlay"
        })
        {
            if (FindName(name) is ContentControl overlay)
            {
                overlay.Visibility = Visibility.Collapsed;
                SetInputErrorState(overlay, false);
            }
        }
    }

    /// <summary>
    /// 切换输入框底色状态：错误时 #33C60E0E 填充 + #CCC60E0E 描边，
    /// 正常时恢复 #33EEEEEE 填充、无描边。
    /// </summary>
    private static void SetInputErrorState(DependencyObject input, bool isError)
    {
        if (FindInputBorder(input) is not Path border) return;

        border.Fill = isError ? s_inputErrorFill : s_inputNormalFill;
        border.Stroke = isError ? s_inputErrorStroke : null;
        border.StrokeThickness = isError ? 1 : 0;
    }

    /// <summary>向上查找输入框的切角背景 Path（输入区域 Grid 的第一个 Path 子元素）。</summary>
    private static Path? FindInputBorder(DependencyObject start)
    {
        DependencyObject? node = start;
        while (node != null)
        {
            if (node is Panel panel)
            {
                foreach (var child in panel.Children)
                {
                    if (child is Path path)
                        return path;
                }
            }
            node = VisualTreeHelper.GetParent(node);
        }
        return null;
    }

    /// <summary>判断某文本框当前是否显示错误提示（错误显示中不恢复占位水印，避免重叠）。</summary>
    private bool IsErrorVisible(FrameworkElement input)
    {
        string? overlayName = input.Name switch
        {
            "LoginEmailTextBox" => "LoginEmailErrorOverlay",
            "RegisterEmailTextBox" => "RegisterEmailErrorOverlay",
            "RegisterUsernameTextBox" => "RegisterUsernameErrorOverlay",
            "RegisterVerificationCodeTextBox" => "RegisterVerificationCodeErrorOverlay",
            "RebindEmailTextBox" => "RebindEmailErrorOverlay",
            "RebindCodeTextBox" => "RebindCodeErrorOverlay",
            "ForgotPasswordEmailTextBox" => "ForgotPasswordEmailErrorOverlay",
            "ForgotPasswordVerificationCodeTextBox" => "ForgotPasswordVerificationCodeErrorOverlay",
            _ => null
        };
        return overlayName != null && FindName(overlayName) is ContentControl overlay
            && overlay.Visibility == Visibility.Visible;
    }

    /// <summary>简单邮箱格式校验。</summary>
    private static bool IsValidEmail(string email) => s_emailRegex.IsMatch(email);

    // ════════════════════════════════════════════════════════════════
    // 用户协议勾选校验（未勾选 → 抖动 checkbox 提醒）
    // ════════════════════════════════════════════════════════════════

    /// <summary>校验用户协议是否勾选：未勾选则抖动 checkbox 提醒。返回 true 表示未勾选（应中止登录/注册操作）。</summary>
    private bool CheckAgreement(CheckBox checkbox)
    {
        if (checkbox.IsChecked == true) return false;
        ShakeCheckBox(checkbox);
        return true;
    }

    /// <summary>水平抖动指定元素（左右快速摆动后归位）以吸引注意。</summary>
    private void ShakeCheckBox(FrameworkElement element)
    {
        var transform = element.RenderTransform as TranslateTransform;
        if (transform == null)
        {
            transform = new TranslateTransform();
            element.RenderTransform = transform;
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

    // ════════════════════════════════════════════════════════════════
    // 业务操作
    // ════════════════════════════════════════════════════════════════

    private async void LoginButton_Click(object sender, RoutedEventArgs e)
    {
        Debug.WriteLine("[LoginPopup] === 登录按钮点击 ===");
        if (App.UserApi == null)
        {
            Debug.WriteLine("[LoginPopup] App.UserApi 为 null！请检查 App.xaml.cs 是否初始化了 UserApiService");
            return;
        }

        ClearAllErrors();

        // 用户协议未勾选 → 抖动提醒并中止登录
        if (CheckAgreement(AgreementCheckBox))
            return;

        var email = GetActualText(LoginEmailTextBox, "Login.EmailPlaceholder");
        var password = LoginPasswordBox.Password;
        Debug.WriteLine($"[LoginPopup] 邮箱={email}, 密码长度={password.Length}");

        // 先检查邮箱是否为空 → "邮箱不能为空"
        if (string.IsNullOrWhiteSpace(email))
        {
            Debug.WriteLine("[LoginPopup] 邮箱为空，显示错误提示");
            ShowTextError(LoginEmailTextBox, LoginEmailErrorOverlay, LocalizationService.Instance["Login.EmailRequired"]);
            return;
        }
        // 密码登录仅支持邮箱（传用户名会返回 AUTH_INVALID_CREDENTIALS）→ 本地先校验邮箱格式
        if (!IsValidEmail(email))
        {
            ShowTextError(LoginEmailTextBox, LoginEmailErrorOverlay, LocalizationService.Instance["Login.InvalidEmailFormat"]);
            return;
        }
        // 再检查密码是否为空 → "密码不能为空"
        if (password.Length == 0)
        {
            Debug.WriteLine("[LoginPopup] 密码为空，显示错误提示");
            ShowPasswordError(LoginPasswordBox, LoginPasswordPlaceholder, LoginPasswordEyeBtn,
                LoginPasswordErrorOverlay, LocalizationService.Instance["Login.PasswordRequired"], "overlay_LoginPassword");
            return;
        }

        Debug.WriteLine("[LoginPopup] 调用 LoginPasswordAsync...");
        Debug.WriteLine($"[LoginPopup] UserApi.IsLoggedIn (调用前): {App.UserApi.IsLoggedIn}");
        Debug.WriteLine($"[LoginPopup] UserApi.CurrentUser (调用前): {(App.UserApi.CurrentUser != null ? App.UserApi.CurrentUser.Username : "null")}");

        var result = await App.UserApi.LoginPasswordAsync(email, password);

        Debug.WriteLine($"[LoginPopup] LoginPasswordAsync 返回: IsSuccess={result.IsSuccess}");
        Debug.WriteLine($"[LoginPopup] Data?.Jwt: {(result.Data != null && !string.IsNullOrEmpty(result.Data.Jwt) ? "***" + result.Data.Jwt.Substring(result.Data.Jwt.Length - 10, 10) : "null")}");
        Debug.WriteLine($"[LoginPopup] Data?.User: {(result.Data?.User != null ? result.Data.User.Username + "/" + result.Data.User.Email : "null")}");
        Debug.WriteLine($"[LoginPopup] UserApi.IsLoggedIn (调用后): {App.UserApi.IsLoggedIn}");
        Debug.WriteLine($"[LoginPopup] UserApi.CurrentUser (调用后): {(App.UserApi.CurrentUser != null ? App.UserApi.CurrentUser.Username : "null")}");

        if (result.IsSuccess)
        {
            Debug.WriteLine("[LoginPopup] 登录成功，调用 LoginSuccessful()");
            LoginSuccessful();
        }
        else
        {
            Debug.WriteLine($"[LoginPopup] 登录失败: {result.ErrorCode} / {result.ErrorMessage}");
            // 账号未激活 → 提示先完成注册激活
            if (result.ErrorCode == "AUTH_USER_NOT_ACTIVATED")
            {
                ShowTextError(LoginEmailTextBox, LoginEmailErrorOverlay, LocalizationService.Instance["Login.AccountNotActivated"]);
                return;
            }
            // 登录失败（AUTH_INVALID_CREDENTIALS 等）：清空密码并显示"邮箱或密码不正确"
            ShowPasswordError(LoginPasswordBox, LoginPasswordPlaceholder, LoginPasswordEyeBtn,
                LoginPasswordErrorOverlay, LocalizationService.Instance["Login.InvalidCredentials"], "overlay_LoginPassword");
        }
    }

    private async void RegisterButton_Click(object sender, RoutedEventArgs e)
    {
        if (App.UserApi == null) return;

        ClearAllErrors();

        // 用户协议未勾选 → 抖动提醒并中止注册
        if (CheckAgreement(RegisterAgreementCheckBox))
            return;

        var email = GetActualText(RegisterEmailTextBox, "Login.EmailPlaceholder");
        // 用户名以提交时的当前值为准（支持取码后改名）
        var username = GetActualText(RegisterUsernameTextBox, "Login.UsernamePlaceholder");
        var code = GetActualText(RegisterVerificationCodeTextBox, "Settings.VerificationCodePlaceholder");
        var password = RegisterPasswordBox.Password;

        // 兜底：邮箱为空（正常流程在获取验证码时已校验，此处只为接口能正常调用）
        if (string.IsNullOrWhiteSpace(email))
        {
            ShowTextError(RegisterEmailTextBox, RegisterEmailErrorOverlay, LocalizationService.Instance["Login.EmailRequired"]);
            return;
        }
        if (!IsValidEmail(email))
        {
            ShowTextError(RegisterEmailTextBox, RegisterEmailErrorOverlay, LocalizationService.Instance["Login.InvalidEmailFormat"]);
            return;
        }
        if (string.IsNullOrWhiteSpace(username) || username.Length < 2 || username.Length > 20)
        {
            ShowTextError(RegisterUsernameTextBox, RegisterUsernameErrorOverlay, LocalizationService.Instance["Login.InvalidUsernameLength"]);
            return;
        }
        // 验证码为空 → "当前验证码错误"
        if (string.IsNullOrWhiteSpace(code))
        {
            ShowTextError(RegisterVerificationCodeTextBox, RegisterVerificationCodeErrorOverlay, LocalizationService.Instance["Login.InvalidCode"]);
            return;
        }
        // 新流程密码随注册按钮提交 → 本地先校验长度与一致性
        if (password.Length < 8)
        {
            ShowPasswordError(RegisterPasswordBox, RegisterPasswordPlaceholder, RegisterPasswordEyeBtn,
                RegisterPasswordErrorOverlay, LocalizationService.Instance["Login.PasswordTooShort"], "overlay_RegisterPassword");
            return;
        }
        if (RegisterConfirmPasswordBox.Password != password)
        {
            ShowPasswordError(RegisterConfirmPasswordBox, RegisterConfirmPasswordPlaceholder, RegisterConfirmPasswordEyeBtn,
                RegisterConfirmPasswordErrorOverlay, LocalizationService.Instance["Login.PasswordMismatch"], "overlay_RegisterConfirmPassword");
            return;
        }

        // 激活账号：携带密码与最终用户名（验证码在密码校验失败时不会作废，可修正后重试）
        var verifyResult = await App.UserApi.VerifyOtpAsync(email, code, password, username);
        if (verifyResult.IsSuccess)
        {
            // 注册成功：不弹提示，直接完成登录并隐藏弹窗
            SwitchToLoginPanel();
            LoginSuccessful();
            return;
        }

        switch (verifyResult.ErrorCode)
        {
            case "VALIDATION_FIELD_MISSING":
                // details.fields 含 password = 服务端要求补密码
                ShowPasswordError(RegisterPasswordBox, RegisterPasswordPlaceholder, RegisterPasswordEyeBtn,
                    RegisterPasswordErrorOverlay, LocalizationService.Instance["Login.PasswordRequired"], "overlay_RegisterPassword");
                return;
            case "VALIDATION_PASSWORD_LENGTH":
                ShowPasswordError(RegisterPasswordBox, RegisterPasswordPlaceholder, RegisterPasswordEyeBtn,
                    RegisterPasswordErrorOverlay, LocalizationService.Instance["Login.PasswordTooShort"], "overlay_RegisterPassword");
                return;
            case "VALIDATION_USERNAME_LENGTH":
            case "VALIDATION_USERNAME_FORMAT":
                ShowTextError(RegisterUsernameTextBox, RegisterUsernameErrorOverlay, verifyResult.ErrorMessage
                    ?? LocalizationService.Instance["Login.InvalidUsernameFormat"]);
                return;
            case "AUTH_EMAIL_TAKEN":
                ShowTextError(RegisterEmailTextBox, RegisterEmailErrorOverlay, LocalizationService.Instance["Login.EmailTaken"]);
                return;
            case "OTP_INVALID":
            case "OTP_EXPIRED":
            case "OTP_MAX_ATTEMPTS":
                ShowTextError(RegisterVerificationCodeTextBox, RegisterVerificationCodeErrorOverlay,
                    LocalizationService.Instance["Login.InvalidCode"]);
                return;
            default:
                MessageBox.Show(verifyResult.ErrorMessage ?? "Registration failed", "Register", MessageBoxButton.OK);
                return;
        }
    }

    private async void LoginSuccessful()
    {
        Debug.WriteLine("[LoginPopup] LoginSuccessful: 登录成功，隐藏弹窗，通知 MainWindow 刷新登录状态");

        // 登录接口返回的 user 不含头像，先拉取 users/me 补齐完整资料（含头像）再刷新 UI
        if (App.UserApi != null)
            await App.UserApi.RefreshCurrentUserAsync();

        // 登录成功时，通知正在显示的设置页面立刻刷新
        if (Window.GetWindow(this) is MainWindow mainWindow)
        {
            // 立即刷新（如果设置页面当前正在显示）
            var settingsView = mainWindow.GetCurrentSettingsView();
            if (settingsView != null)
            {
                Debug.WriteLine("[LoginPopup] 设置页面当前可见，直接刷新");
                settingsView.RefreshLoginState();
            }
            else
            {
                Debug.WriteLine("[LoginPopup] 设置页面当前不可见，将在用户导航到设置时通过 Loaded 事件刷新");
            }
        }

        Hide();
    }

    private static string GetActualText(TextBox tb, string placeholderKey)
    {
        var placeholder = LocalizationService.Instance[placeholderKey];
        return tb.Text == placeholder ? "" : tb.Text;
    }

    private void TermsLink_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        ShowAgreementDialog(showPrivacy: false);
    }

    private void ShowAgreementDialog(bool showPrivacy)
    {
        var dialog = new AgreementDialogWindow(showPrivacy);
        var owner = Window.GetWindow(this);
        if (owner != null) dialog.Owner = owner;

        // 只隐藏登录弹窗主体，保留登录页的半透明遮罩，避免协议弹窗出现前背景闪烁
        var bodyWasVisible = PopupBody.Visibility == Visibility.Visible;
        PopupBody.Visibility = Visibility.Collapsed;
        try
        {
            dialog.ShowDialog();
        }
        finally
        {
            if (bodyWasVisible) PopupBody.Visibility = Visibility.Visible;
        }
    }

    /// <summary>
    /// 启动"获取验证码"按钮倒计时：禁用按钮、半透明，每秒更新剩余秒数；
    /// 倒计时结束恢复按钮可用和本地化文案。用于发送成功后的 60 秒冷却、以及 OTP_COOLDOWN / 429 限流。
    /// </summary>
    /// <param name="button">获取验证码按钮</param>
    /// <param name="textBlockName">按钮模板内文案 TextBlock 的 x:Name</param>
    /// <param name="placeholderKey">倒计时结束后恢复显示的本地化文案键</param>
    /// <param name="seconds">倒计时总秒数</param>
    private void StartCodeCountdown(Button button, string textBlockName, string placeholderKey, int seconds)
    {
        if (button.Template?.FindName(textBlockName, button) is not TextBlock text)
            return;
        if (seconds <= 0) seconds = 60;

        button.IsEnabled = false;
        button.Opacity = 0.5;
        text.Text = $"{seconds}s";

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        var remaining = seconds;
        timer.Tick += (_, _) =>
        {
            remaining--;
            if (remaining <= 0)
            {
                timer.Stop();
                text.Text = LocalizationService.Instance[placeholderKey];
                button.IsEnabled = true;
                button.Opacity = 1.0;
            }
            else
            {
                text.Text = $"{remaining}s";
            }
        };
        timer.Start();
    }

    private async void GetRegisterVerificationCode_Click(object sender, RoutedEventArgs e)
    {
        if (App.UserApi == null) return;
        ClearAllErrors();
        var email = GetActualText(RegisterEmailTextBox, "Login.EmailPlaceholder");
        var username = GetActualText(RegisterUsernameTextBox, "Login.UsernamePlaceholder");

        // 邮箱为空 → "邮箱不能为空"
        if (string.IsNullOrWhiteSpace(email))
        {
            ShowTextError(RegisterEmailTextBox, RegisterEmailErrorOverlay, LocalizationService.Instance["Login.EmailRequired"]);
            return;
        }
        // 邮箱格式不正确 → "邮箱格式不正确"
        if (!IsValidEmail(email))
        {
            ShowTextError(RegisterEmailTextBox, RegisterEmailErrorOverlay, LocalizationService.Instance["Login.InvalidEmailFormat"]);
            return;
        }
        // 用户名长度不符或为空 → "请输入 2-20 个字符的用户名"
        if (string.IsNullOrWhiteSpace(username) || username.Length < 2 || username.Length > 20)
        {
            ShowTextError(RegisterUsernameTextBox, RegisterUsernameErrorOverlay, LocalizationService.Instance["Login.InvalidUsernameLength"]);
            return;
        }
        // POST /api/auth/local/register-otp：创建未激活账号并发送验证码（此时不传密码，密码随注册按钮提交）
        var result = await App.UserApi.RegisterOtpAsync(email, username);
        if (result.IsSuccess)
        {
            // 发送成功 → 进入 60 秒冷却，按钮倒计时防重复点击
            StartCodeCountdown(GetRegisterCodeButton, "GetRegisterCodeText", "Settings.GetVerificationCode",
                result.RetryAfterSeconds ?? 60);
            return;
        }

        // 邮箱已被注册 → "该邮箱已被注册"
        if (result.ErrorCode == "AUTH_EMAIL_TAKEN")
        {
            ShowTextError(RegisterEmailTextBox, RegisterEmailErrorOverlay, LocalizationService.Instance["Login.EmailTaken"]);
            return;
        }

        // 限流 / 冷却 → 启动按钮倒计时（429 优先用服务端返回的 retry_after，冷却默认 60 秒）
        var cooldownSeconds = result.RetryAfterSeconds ?? (result.ErrorCode == "OTP_COOLDOWN" ? 60 : (int?)null);
        if (cooldownSeconds.HasValue)
        {
            StartCodeCountdown(GetRegisterCodeButton, "GetRegisterCodeText", "Settings.GetVerificationCode",
                cooldownSeconds.Value);
        }

        // 明确的业务错误码（校验失败 / 冷却中 / 限流 / 发送失败）→ 直接展示服务端文案
        switch (result.ErrorCode)
        {
            case "OTP_COOLDOWN":
            case "SYSTEM_RATE_LIMITED":
            case "VALIDATION_FIELD_MISSING":
            case "VALIDATION_EMAIL_FORMAT":
            case "VALIDATION_USERNAME_LENGTH":
            case "VALIDATION_USERNAME_FORMAT":
            case "OTP_SEND_FAILED":
                MessageBox.Show(result.ErrorMessage ?? "Failed to send code", "Register", MessageBoxButton.OK);
                return;
        }

        // 未识别的客户端错误（可能是"已注册未激活"场景）→ 尝试重发验证码（邮箱未被其他激活用户占用时有效）
        if (result.IsClientError)
        {
            await App.UserApi.ResendOtpAsync(email);
        }
        else
        {
            MessageBox.Show(result.ErrorMessage ?? "Failed to send code", "Register", MessageBoxButton.OK);
        }
    }

    // ════════════════════════════════════════════════════════════════
    // 找回密码表单
    // ════════════════════════════════════════════════════════════════

    private void ForgotPasswordInput_GotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox tb) return;
        string? placeholderKey = tb.Name switch
        {
            "ForgotPasswordEmailTextBox" => "Login.EmailPlaceholder",
            "ForgotPasswordVerificationCodeTextBox" => "Settings.VerificationCodePlaceholder",
            _ => null
        };
        if (placeholderKey != null && tb.Text == LocalizationService.Instance[placeholderKey])
        {
            tb.Text = string.Empty;
            tb.Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238));
        }
    }

    private void ForgotPasswordInput_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox tb) return;
        if (IsErrorVisible(tb)) return;
        string? placeholderKey = tb.Name switch
        {
            "ForgotPasswordEmailTextBox" => "Login.EmailPlaceholder",
            "ForgotPasswordVerificationCodeTextBox" => "Settings.VerificationCodePlaceholder",
            _ => null
        };
        if (placeholderKey != null && string.IsNullOrWhiteSpace(tb.Text))
        {
            tb.Foreground = new SolidColorBrush(Color.FromArgb(0x99, 238, 238, 238));
            tb.Text = LocalizationService.Instance[placeholderKey];
        }
    }

    private void ClearForgotPasswordInput_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string name)
        {
            var element = FindName(name);
            if (element is TextBox tb)
            {
                tb.Text = string.Empty;
                tb.Focus();
            }
        }
    }

    private async void GetForgotPasswordVerificationCode_Click(object sender, RoutedEventArgs e)
    {
        if (App.UserApi == null) return;
        ClearAllErrors();
        var email = GetActualText(ForgotPasswordEmailTextBox, "Login.EmailPlaceholder");

        // 邮箱为空 → "邮箱不能为空"
        if (string.IsNullOrWhiteSpace(email))
        {
            ShowTextError(ForgotPasswordEmailTextBox, ForgotPasswordEmailErrorOverlay, LocalizationService.Instance["Login.EmailRequired"]);
            return;
        }
        // 邮箱格式不正确 → "邮箱格式不正确"
        if (!IsValidEmail(email))
        {
            ShowTextError(ForgotPasswordEmailTextBox, ForgotPasswordEmailErrorOverlay, LocalizationService.Instance["Login.InvalidEmailFormat"]);
            return;
        }

        var result = await App.UserApi.ForgotPasswordAsync(email);
        if (result.IsSuccess)
        {
            // 发送成功 → 60 秒冷却，按钮倒计时防重复点击
            StartCodeCountdown(GetForgotPasswordCodeButton, "GetForgotPasswordCodeText", "Settings.GetVerificationCode",
                result.RetryAfterSeconds ?? 60);
            return;
        }

        // 限流 / 冷却 → 启动按钮倒计时（429 优先用服务端返回的 retry_after，冷却默认 60 秒）
        var cooldownSeconds = result.RetryAfterSeconds ?? (result.ErrorCode == "OTP_COOLDOWN" ? 60 : (int?)null);
        if (cooldownSeconds.HasValue)
        {
            StartCodeCountdown(GetForgotPasswordCodeButton, "GetForgotPasswordCodeText", "Settings.GetVerificationCode",
                cooldownSeconds.Value);
        }

        // 其他错误 → 展示服务端文案
        MessageBox.Show(result.ErrorMessage ?? "Failed to send code", "Reset Password", MessageBoxButton.OK);
    }

    private async void ResetPasswordRequest_Click(object sender, RoutedEventArgs e)
    {
        if (App.UserApi == null) return;
        ClearAllErrors();
        var email = GetActualText(ForgotPasswordEmailTextBox, "Login.EmailPlaceholder");
        var code = GetActualText(ForgotPasswordVerificationCodeTextBox, "Settings.VerificationCodePlaceholder");

        // 先检查邮箱是否为空 → "邮箱不能为空"
        if (string.IsNullOrWhiteSpace(email))
        {
            ShowTextError(ForgotPasswordEmailTextBox, ForgotPasswordEmailErrorOverlay, LocalizationService.Instance["Login.EmailRequired"]);
            return;
        }
        // 再检查邮箱格式是否正确 → "邮箱格式不正确"
        if (!IsValidEmail(email))
        {
            ShowTextError(ForgotPasswordEmailTextBox, ForgotPasswordEmailErrorOverlay, LocalizationService.Instance["Login.InvalidEmailFormat"]);
            return;
        }
        // 检查验证码（为空也视为有误）→ "当前验证码错误"
        if (string.IsNullOrWhiteSpace(code))
        {
            ShowTextError(ForgotPasswordVerificationCodeTextBox, ForgotPasswordVerificationCodeErrorOverlay, LocalizationService.Instance["Login.InvalidCode"]);
            return;
        }

        // 身份确认：校验验证码，通过后签发 step-up JWT（5 分钟有效），再进入第二步设置新密码
        var result = await App.UserApi.VerifyStepupAsync(email, code);
        if (result.IsSuccess && result.Data != null && !string.IsNullOrEmpty(result.Data.StepupJwt))
        {
            _stepupJwt = result.Data.StepupJwt;
            ForgotPasswordStep1Panel.Visibility = Visibility.Collapsed;
            ForgotPasswordStep2Panel.Visibility = Visibility.Visible;
            return;
        }

        // 验证码错误 / 过期 / 次数用尽 → 清空验证码输入框并显示"当前验证码错误"
        if (result.ErrorCode is "OTP_INVALID" or "OTP_MAX_ATTEMPTS" or "OTP_EXPIRED")
        {
            ShowTextError(ForgotPasswordVerificationCodeTextBox, ForgotPasswordVerificationCodeErrorOverlay, LocalizationService.Instance["Login.InvalidCode"]);
            return;
        }
        MessageBox.Show(result.ErrorMessage ?? "验证码错误", "Reset Password", MessageBoxButton.OK);
    }

    private void ForgotNewPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        ForgotNewPasswordPlaceholder.Visibility = string.IsNullOrEmpty(ForgotNewPasswordBox.Password)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ForgotNewPasswordBox_GotFocus(object sender, RoutedEventArgs e)
        => ForgotNewPasswordPlaceholder.Visibility = Visibility.Collapsed;

    private void ForgotNewPasswordBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(ForgotNewPasswordBox.Password))
            ForgotNewPasswordPlaceholder.Visibility = Visibility.Visible;
    }

    private void ClearForgotNewPassword_Click(object sender, RoutedEventArgs e)
    {
        ForgotNewPasswordBox.Password = string.Empty;
        ForgotNewPasswordBox.Focus();
        RemoveOverlayTextBox(ForgotNewPasswordBox, "overlay_ForgotNewPassword");
        ForgotNewPasswordBox.Visibility = Visibility.Visible;
        ResetEyeIcon(ForgotNewPasswordEyeBtn);
        ForgotNewPasswordPlaceholder.Visibility = Visibility.Collapsed;
    }

    private void ToggleForgotNewPasswordVisibility_Click(object sender, RoutedEventArgs e)
    {
        TogglePasswordVisibilityInner(ForgotNewPasswordEyeBtn, ForgotNewPasswordBox, ForgotNewPasswordPlaceholder, "overlay_ForgotNewPassword");
    }

    private void ForgotConfirmNewPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        ForgotConfirmNewPasswordPlaceholder.Visibility = string.IsNullOrEmpty(ForgotConfirmNewPasswordBox.Password)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ForgotConfirmNewPasswordBox_GotFocus(object sender, RoutedEventArgs e)
        => ForgotConfirmNewPasswordPlaceholder.Visibility = Visibility.Collapsed;

    private void ForgotConfirmNewPasswordBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(ForgotConfirmNewPasswordBox.Password))
            ForgotConfirmNewPasswordPlaceholder.Visibility = Visibility.Visible;
    }

    private void ClearForgotConfirmNewPassword_Click(object sender, RoutedEventArgs e)
    {
        ForgotConfirmNewPasswordBox.Password = string.Empty;
        ForgotConfirmNewPasswordBox.Focus();
        RemoveOverlayTextBox(ForgotConfirmNewPasswordBox, "overlay_ForgotConfirmNewPassword");
        ForgotConfirmNewPasswordBox.Visibility = Visibility.Visible;
        ForgotConfirmNewPasswordPlaceholder.Visibility = Visibility.Collapsed;
    }

    private void ToggleForgotConfirmNewPasswordVisibility_Click(object sender, RoutedEventArgs e)
    {
        TogglePasswordVisibilityInner(ForgotConfirmNewPasswordEyeBtn, ForgotConfirmNewPasswordBox, ForgotConfirmNewPasswordPlaceholder, "overlay_ForgotConfirmNewPassword");
    }

    private async void SetNewPasswordNext_Click(object sender, RoutedEventArgs e)
    {
        if (App.UserApi == null || string.IsNullOrEmpty(_stepupJwt)) return;

        ClearAllErrors();
        var newPassword = ForgotNewPasswordBox.Password;
        var confirmPassword = ForgotConfirmNewPasswordBox.Password;

        // 新密码长度至少 8 位 → "请输入至少 8 位的密码"
        if (newPassword.Length < 8)
        {
            ShowPasswordError(ForgotNewPasswordBox, ForgotNewPasswordPlaceholder, ForgotNewPasswordEyeBtn,
                ForgotNewPasswordErrorOverlay, LocalizationService.Instance["Login.PasswordTooShort"], "overlay_ForgotNewPassword");
            return;
        }
        // 确认新密码与密码一致 → "两次输入的密码不一致"
        if (confirmPassword != newPassword)
        {
            ShowPasswordError(ForgotConfirmNewPasswordBox, ForgotConfirmNewPasswordPlaceholder, ForgotConfirmNewPasswordEyeBtn,
                ForgotConfirmNewPasswordErrorOverlay, LocalizationService.Instance["Login.PasswordMismatch"], "overlay_ForgotConfirmNewPassword");
            return;
        }

        // 凭第一步身份确认签发的 step-up JWT 设置新密码（本接口不签发登录凭证，成功后回登录页用新密码登录）
        var result = await App.UserApi.ResetPasswordAsync(_stepupJwt, newPassword);
        if (result.IsSuccess)
        {
            _stepupJwt = null; // 用后即弃
            ForgotPasswordStep2Panel.Visibility = Visibility.Collapsed;
            ForgotPasswordStep3Panel.Visibility = Visibility.Visible;
            return;
        }

        // step-up 凭证缺失 / 无效 / 过期 → 身份确认已失效，回到第一步重新发码
        if (result.ErrorCode is "STEPUP_TOKEN_MISSING" or "STEPUP_TOKEN_INVALID" or "STEPUP_TOKEN_EXPIRED" or "STEPUP_WRONG_PURPOSE")
        {
            MessageBox.Show(result.ErrorMessage ?? "身份验证已失效，请重新操作", "Reset Password", MessageBoxButton.OK);
            SwitchToForgotPasswordPanel();
            return;
        }

        MessageBox.Show(result.ErrorMessage ?? "Password reset failed", "Reset Password", MessageBoxButton.OK);
    }

    // ════════════════════════════════════════════════════════════════
    // 修改密码
    // ════════════════════════════════════════════════════════════════

    /// <summary>根据密码框定位对应的占位水印。</summary>
    private TextBlock? GetChangePasswordPlaceholder(object sender) => sender switch
    {
        PasswordBox pb when ReferenceEquals(pb, ChangeCurrentPasswordBox) => ChangeCurrentPasswordPlaceholder,
        PasswordBox pb when ReferenceEquals(pb, ChangeNewPasswordBox) => ChangeNewPasswordPlaceholder,
        PasswordBox pb when ReferenceEquals(pb, ChangeConfirmPasswordBox) => ChangeConfirmPasswordPlaceholder,
        _ => null
    };

    private void ChangePasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        var pb = (PasswordBox)sender;
        var placeholder = GetChangePasswordPlaceholder(pb);
        if (placeholder == null) return;
        placeholder.Visibility = string.IsNullOrEmpty(pb.Password) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ChangePasswordBox_GotFocus(object sender, RoutedEventArgs e)
    {
        GetChangePasswordPlaceholder(sender)?.SetCurrentValue(VisibilityProperty, Visibility.Collapsed);
    }

    private void ChangePasswordBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not PasswordBox pb) return;
        var placeholder = GetChangePasswordPlaceholder(pb);
        if (placeholder == null) return;
        placeholder.Visibility = string.IsNullOrEmpty(pb.Password) ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>清除指定密码框内容（Tag 定位：ChangeCurrentPassword / ChangeNewPassword / ChangeConfirmPassword）。</summary>
    private void ClearChangePassword_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        var (pb, placeholder, eyeBtn, overlayTag) = tag switch
        {
            "ChangeCurrentPassword" => (ChangeCurrentPasswordBox, ChangeCurrentPasswordPlaceholder, ChangeCurrentPasswordEyeBtn, "overlay_ChangeCurrentPassword"),
            "ChangeNewPassword" => (ChangeNewPasswordBox, ChangeNewPasswordPlaceholder, ChangeNewPasswordEyeBtn, "overlay_ChangeNewPassword"),
            "ChangeConfirmPassword" => (ChangeConfirmPasswordBox, ChangeConfirmPasswordPlaceholder, ChangeConfirmPasswordEyeBtn, "overlay_ChangeConfirmPassword"),
            _ => (null, null, null, string.Empty)
        };
        if (pb == null) return;
        pb.Password = string.Empty;
        pb.Visibility = Visibility.Visible;
        pb.Focus();
        RemoveOverlayTextBox(pb, overlayTag);
        if (eyeBtn != null) ResetEyeIcon(eyeBtn);
        if (placeholder != null) placeholder.Visibility = Visibility.Collapsed;
    }

    /// <summary>切换密码可见性（Tag 定位对应密码框）。</summary>
    private void ToggleChangePasswordVisibility_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        switch (tag)
        {
            case "ChangeCurrentPassword":
                TogglePasswordVisibilityInner(ChangeCurrentPasswordEyeBtn, ChangeCurrentPasswordBox, ChangeCurrentPasswordPlaceholder, "overlay_ChangeCurrentPassword");
                break;
            case "ChangeNewPassword":
                TogglePasswordVisibilityInner(ChangeNewPasswordEyeBtn, ChangeNewPasswordBox, ChangeNewPasswordPlaceholder, "overlay_ChangeNewPassword");
                break;
            case "ChangeConfirmPassword":
                TogglePasswordVisibilityInner(ChangeConfirmPasswordEyeBtn, ChangeConfirmPasswordBox, ChangeConfirmPasswordPlaceholder, "overlay_ChangeConfirmPassword");
                break;
        }
    }

    /// <summary>
    /// 提交修改密码：校验后调用 ChangePasswordAsync；
    /// 成功切换到"密码修改成功"页，失败按错误码在对应输入框显示提示。
    /// </summary>
    private async void ChangePasswordConfirm_Click(object sender, RoutedEventArgs e)
    {
        if (App.UserApi == null || !App.UserApi.IsLoggedIn) return;
        ClearAllErrors();

        var cur = ChangeCurrentPasswordBox.Password;
        var nw = ChangeNewPasswordBox.Password;
        var cf = ChangeConfirmPasswordBox.Password;

        if (string.IsNullOrEmpty(cur))
        {
            ShowPasswordError(ChangeCurrentPasswordBox, ChangeCurrentPasswordPlaceholder, ChangeCurrentPasswordEyeBtn,
                ChangeCurrentPasswordErrorOverlay, LocalizationService.Instance["Login.PasswordRequired"], "overlay_ChangeCurrentPassword");
            return;
        }
        if (nw.Length < 8)
        {
            ShowPasswordError(ChangeNewPasswordBox, ChangeNewPasswordPlaceholder, ChangeNewPasswordEyeBtn,
                ChangeNewPasswordErrorOverlay, LocalizationService.Instance["Login.PasswordTooShort"], "overlay_ChangeNewPassword");
            return;
        }
        if (cf != nw)
        {
            ShowPasswordError(ChangeConfirmPasswordBox, ChangeConfirmPasswordPlaceholder, ChangeConfirmPasswordEyeBtn,
                ChangeConfirmPasswordErrorOverlay, LocalizationService.Instance["Login.PasswordMismatch"], "overlay_ChangeConfirmPassword");
            return;
        }

        var result = await App.UserApi.ChangePasswordAsync(cur, nw, cf);
        if (result.IsSuccess)
        {
            ResetChangePasswordInputs();
            SwitchToChangePasswordSuccessPanel();
            return;
        }

        switch (result.ErrorCode)
        {
            case "AUTH_WRONG_PASSWORD":
                ShowPasswordError(ChangeCurrentPasswordBox, ChangeCurrentPasswordPlaceholder, ChangeCurrentPasswordEyeBtn,
                    ChangeCurrentPasswordErrorOverlay, LocalizationService.Instance["Settings.ErrorCurrentPassword"], "overlay_ChangeCurrentPassword");
                return;
            case "VALIDATION_PASSWORD_LENGTH":
                ShowPasswordError(ChangeNewPasswordBox, ChangeNewPasswordPlaceholder, ChangeNewPasswordEyeBtn,
                    ChangeNewPasswordErrorOverlay, LocalizationService.Instance["Login.PasswordTooShort"], "overlay_ChangeNewPassword");
                return;
            case "VALIDATION_PASSWORD_MISMATCH":
                ShowPasswordError(ChangeConfirmPasswordBox, ChangeConfirmPasswordPlaceholder, ChangeConfirmPasswordEyeBtn,
                    ChangeConfirmPasswordErrorOverlay, LocalizationService.Instance["Login.PasswordMismatch"], "overlay_ChangeConfirmPassword");
                return;
            case "VALIDATION_PASSWORD_SAME":
                ShowPasswordError(ChangeNewPasswordBox, ChangeNewPasswordPlaceholder, ChangeNewPasswordEyeBtn,
                    ChangeNewPasswordErrorOverlay, LocalizationService.Instance["Login.PasswordSame"], "overlay_ChangeNewPassword");
                return;
            default:
                MessageBox.Show(result.ErrorMessage ?? "Password change failed", "Change Password", MessageBoxButton.OK);
                return;
        }
    }

    /// <summary>切换到「密码修改成功」页。</summary>
    private void SwitchToChangePasswordSuccessPanel()
    {
        ChangePasswordFormPanel.Visibility = Visibility.Collapsed;
        ChangePasswordSuccessPanel.Visibility = Visibility.Visible;
    }

    /// <summary>成功页「返回」：直接关闭弹窗（不回到登录表单）。</summary>
    private void ChangePasswordSuccessBack_Click(object sender, RoutedEventArgs e) => Hide();

    /// <summary>修改密码 / 邮箱换绑表单的「返回」：关闭弹窗。</summary>
    private void ChangePasswordBack_Click(object sender, RoutedEventArgs e) => Hide();

    // ════════════════════════════════════════════════════════════════
    // 邮箱换绑
    // ════════════════════════════════════════════════════════════════

    // ── Step 1：验证账户 ──────────────────────────────────────────

    private void RebindVerifyPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        RebindVerifyPasswordPlaceholder.Visibility = string.IsNullOrEmpty(RebindVerifyPasswordBox.Password)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RebindVerifyPasswordBox_GotFocus(object sender, RoutedEventArgs e)
        => RebindVerifyPasswordPlaceholder.Visibility = Visibility.Collapsed;

    private void RebindVerifyPasswordBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(RebindVerifyPasswordBox.Password))
            RebindVerifyPasswordPlaceholder.Visibility = Visibility.Visible;
    }

    private void ClearRebindVerifyPassword_Click(object sender, RoutedEventArgs e)
    {
        RebindVerifyPasswordBox.Password = string.Empty;
        RebindVerifyPasswordBox.Visibility = Visibility.Visible;
        RebindVerifyPasswordBox.Focus();
        RemoveOverlayTextBox(RebindVerifyPasswordBox, "overlay_RebindVerifyPassword");
        ResetEyeIcon(RebindVerifyPasswordEyeBtn);
        RebindVerifyPasswordPlaceholder.Visibility = Visibility.Collapsed;
    }

    private void ToggleRebindVerifyPasswordVisibility_Click(object sender, RoutedEventArgs e)
    {
        TogglePasswordVisibilityInner(RebindVerifyPasswordEyeBtn, RebindVerifyPasswordBox, RebindVerifyPasswordPlaceholder, "overlay_RebindVerifyPassword");
    }

    /// <summary>
    /// Step 1「继续」：调用 ① verify-password 校验当前密码。
    /// 密码错误留在本屏提示；通过后记住密码并进入第二屏（第二屏发码时服务端会再次强制校验）。
    /// </summary>
    private async void RebindEmailVerifyContinue_Click(object sender, RoutedEventArgs e)
    {
        if (App.UserApi == null || !App.UserApi.IsLoggedIn) return;
        ClearAllErrors();

        var password = RebindVerifyPasswordBox.Password;
        if (string.IsNullOrEmpty(password))
        {
            ShowPasswordError(RebindVerifyPasswordBox, RebindVerifyPasswordPlaceholder, RebindVerifyPasswordEyeBtn,
                RebindVerifyPasswordErrorOverlay, LocalizationService.Instance["Login.PasswordRequired"], "overlay_RebindVerifyPassword");
            return;
        }

        var result = await App.UserApi.VerifyEmailChangePasswordAsync(password);
        if (result.IsSuccess)
        {
            _rebindPassword = password;
            RebindEmailVerifyPanel.Visibility = Visibility.Collapsed;
            RebindEmailStep2Panel.Visibility = Visibility.Visible;
            return;
        }

        if (result.ErrorCode == "AUTH_WRONG_PASSWORD")
        {
            ShowPasswordError(RebindVerifyPasswordBox, RebindVerifyPasswordPlaceholder, RebindVerifyPasswordEyeBtn,
                RebindVerifyPasswordErrorOverlay, LocalizationService.Instance["Settings.ErrorCurrentPassword"], "overlay_RebindVerifyPassword");
            return;
        }

        MessageBox.Show(result.ErrorMessage ?? "Verification failed", "Rebind Email", MessageBoxButton.OK);
    }

    // ── Step 2：更换绑定邮箱 ──────────────────────────────────────

    private void RebindEmailInput_GotFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox tb) return;
        tb.Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE));
        if (ReferenceEquals(tb, RebindEmailTextBox) && tb.Text == LocalizationService.Instance["Login.NewEmailPlaceholder"])
        {
            tb.Text = string.Empty;
        }
        else if (ReferenceEquals(tb, RebindCodeTextBox) && tb.Text == LocalizationService.Instance["Settings.VerificationCodePlaceholder"])
        {
            tb.Text = string.Empty;
        }
    }

    private void RebindEmailInput_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not TextBox tb) return;
        if (!string.IsNullOrEmpty(tb.Text)) return;
        tb.Foreground = new SolidColorBrush(Color.FromArgb(0x99, 238, 238, 238));
        if (ReferenceEquals(tb, RebindEmailTextBox))
            tb.Text = LocalizationService.Instance["Login.NewEmailPlaceholder"];
        else if (ReferenceEquals(tb, RebindCodeTextBox))
            tb.Text = LocalizationService.Instance["Settings.VerificationCodePlaceholder"];
    }

    private void ClearRebindEmailInput_Click(object sender, RoutedEventArgs e)
    {
        RebindEmailTextBox.Text = LocalizationService.Instance["Login.NewEmailPlaceholder"];
        RebindEmailTextBox.Foreground = new SolidColorBrush(Color.FromArgb(0x99, 238, 238, 238));
        RebindEmailTextBox.Focus();
    }

    /// <summary>
    /// 获取换绑验证码：校验新邮箱后调用 ② send-code（携带第一屏密码，服务端强制校验），
    /// 成功后 60 秒冷却倒计时；验证码只发往新邮箱。
    /// </summary>
    private async void GetRebindCode_Click(object sender, RoutedEventArgs e)
    {
        if (App.UserApi == null || !App.UserApi.IsLoggedIn) return;
        ClearAllErrors();

        var email = GetActualText(RebindEmailTextBox, "Login.NewEmailPlaceholder");
        if (string.IsNullOrWhiteSpace(email))
        {
            ShowTextError(RebindEmailTextBox, RebindEmailErrorOverlay, LocalizationService.Instance["Login.EmailRequired"]);
            return;
        }
        if (!IsValidEmail(email))
        {
            ShowTextError(RebindEmailTextBox, RebindEmailErrorOverlay, LocalizationService.Instance["Login.InvalidEmailFormat"]);
            return;
        }
        // 第一屏未完成密码校验 → 回到第一屏（发码必须携带密码）
        if (string.IsNullOrEmpty(_rebindPassword))
        {
            RebindEmailStep2Panel.Visibility = Visibility.Collapsed;
            RebindEmailVerifyPanel.Visibility = Visibility.Visible;
            return;
        }

        var result = await App.UserApi.SendEmailChangeCodeAsync(_rebindPassword, email);
        if (result.IsSuccess)
        {
            StartCodeCountdown(GetRebindCodeButton, "GetRebindCodeText", "Settings.GetVerificationCode",
                result.RetryAfterSeconds ?? 60);
            return;
        }

        switch (result.ErrorCode)
        {
            case "AUTH_SAME_EMAIL":
                ShowTextError(RebindEmailTextBox, RebindEmailErrorOverlay, LocalizationService.Instance["Login.SameEmail"]);
                return;
            case "AUTH_EMAIL_TAKEN":
                ShowTextError(RebindEmailTextBox, RebindEmailErrorOverlay, LocalizationService.Instance["Login.EmailTaken"]);
                return;
            case "VALIDATION_EMAIL_FORMAT":
                ShowTextError(RebindEmailTextBox, RebindEmailErrorOverlay, LocalizationService.Instance["Login.InvalidEmailFormat"]);
                return;
            case "VALIDATION_FIELD_MISSING":
                ShowTextError(RebindEmailTextBox, RebindEmailErrorOverlay, LocalizationService.Instance["Login.EmailRequired"]);
                return;
            case "AUTH_WRONG_PASSWORD":
                // 密码已失效 → 回到第一屏重新验证
                _rebindPassword = null;
                RebindEmailStep2Panel.Visibility = Visibility.Collapsed;
                RebindEmailVerifyPanel.Visibility = Visibility.Visible;
                ShowPasswordError(RebindVerifyPasswordBox, RebindVerifyPasswordPlaceholder, RebindVerifyPasswordEyeBtn,
                    RebindVerifyPasswordErrorOverlay, LocalizationService.Instance["Settings.ErrorCurrentPassword"], "overlay_RebindVerifyPassword");
                return;
            default:
                // 冷却 / 限流 → 用 retry_after 做按钮倒计时，再展示服务端文案
                var cooldownSeconds = result.RetryAfterSeconds ?? (result.ErrorCode == "OTP_COOLDOWN" ? 60 : (int?)null);
                if (cooldownSeconds.HasValue)
                {
                    StartCodeCountdown(GetRebindCodeButton, "GetRebindCodeText", "Settings.GetVerificationCode",
                        cooldownSeconds.Value);
                }
                MessageBox.Show(result.ErrorMessage ?? "Failed to send code", "Rebind Email", MessageBoxButton.OK);
                return;
        }
    }

    /// <summary>
    /// 确认换绑：只传验证码（绑定目标以服务端 ② 时记录的为准），成功后切换成功页。
    /// 会话不失效，服务端已就地更新本地 CurrentUser（含新 email）并通知 UI 刷新。
    /// </summary>
    private async void RebindEmailConfirm_Click(object sender, RoutedEventArgs e)
    {
        if (App.UserApi == null || !App.UserApi.IsLoggedIn) return;
        ClearAllErrors();

        var code = GetActualText(RebindCodeTextBox, "Settings.VerificationCodePlaceholder");
        if (string.IsNullOrWhiteSpace(code))
        {
            ShowTextError(RebindCodeTextBox, RebindCodeErrorOverlay, LocalizationService.Instance["Login.InvalidCode"]);
            return;
        }

        var result = await App.UserApi.ConfirmEmailChangeAsync(code);
        if (result.IsSuccess)
        {
            _rebindPassword = null;
            RebindEmailStep2Panel.Visibility = Visibility.Collapsed;
            RebindEmailSuccessPanel.Visibility = Visibility.Visible;
            return;
        }

        switch (result.ErrorCode)
        {
            case "OTP_INVALID":
            case "OTP_EXPIRED":
            case "OTP_MAX_ATTEMPTS":
                ShowTextError(RebindCodeTextBox, RebindCodeErrorOverlay, LocalizationService.Instance["Login.InvalidCode"]);
                return;
            case "AUTH_EMAIL_TAKEN":
                ShowTextError(RebindEmailTextBox, RebindEmailErrorOverlay, LocalizationService.Instance["Login.EmailTaken"]);
                return;
            default:
                MessageBox.Show(result.ErrorMessage ?? "Failed to change email", "Rebind Email", MessageBoxButton.OK);
                return;
        }
    }

    private void PrivacyLink_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        e.Handled = true;
        ShowAgreementDialog(showPrivacy: true);
    }
}
