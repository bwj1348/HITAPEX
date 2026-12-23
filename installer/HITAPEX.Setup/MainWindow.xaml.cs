using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using HITAPEX.Setup.Models;
using HITAPEX.Setup.Services;
using HITAPEX.Setup.Views;
using Installer.Core;
using Installer.Core.Models;

namespace HITAPEX.Setup;

/// <summary>
/// 安装向导宿主（三页：Welcome → Progress → Complete）。
/// 无侧栏导航/底栏；关闭操作由页面左上角 X 触发。
/// </summary>
public partial class MainWindow : Window
{
    // 显示缩放（照搬主程序模式）
    private const double DesignWidth = 664;
    private const double DesignHeight = 440;

    private readonly InstallContext _ctx;
    private readonly List<IWizardPage> _pages = new();
    private int _index = -1;
    private bool _installing;
    private bool _installStarted;
    private CustomizePanelWindow? _customPanel;
    private bool _silentUpdate;
    private int _silentExitCode = 1;

    /// <summary>静默更新：解压引擎后台线程的进度落点（只写进度文件，值变化才写）</summary>
    private int _lastWrittenPercent = -1;

    private void OnSilentProgress(InstallProgress p)
    {
        var pct = (int)Math.Round(Math.Clamp(p.Percent, 0, 100));
        if (pct == _lastWrittenPercent) return; // 节流：仅值变化时写，避免每秒数百次磁盘 IO
        _lastWrittenPercent = pct;
        SilentUpdateProgress.Write(pct);
    }

    /// <summary>
    /// 在调用线程上直接执行回调的 IProgress 实现（用于后台解压线程）。
    /// 避免 Progress&lt;T&gt; 将数千次回调投递至 UI Dispatcher 造成队列洪泛、渲染饿死。
    /// </summary>
    private sealed class SilentThreadProgress : IProgress<InstallProgress>
    {
        private readonly Action<InstallProgress> _handler;

        internal SilentThreadProgress(Action<InstallProgress> handler) => _handler = handler;

        public void Report(InstallProgress value) => _handler(value);
    }

    public MainWindow()
    {
        _ctx = App.Context;
        InitializeComponent();

        var welcome = new WelcomePage(_ctx);
        welcome.InstallRequested += OnInstallRequested;
        welcome.CustomizeToggleRequested += ToggleCustomizeHost;

        var progress = new ProgressPage(_ctx);

        var complete = new CompletePage(_ctx);
        complete.LaunchRequested += () => FinishWizard(launchApp: true);

        _pages.Add(welcome);
        _pages.Add(progress);
        _pages.Add(complete);

        foreach (var page in _pages)
            page.StateChanged += OnPageStateChanged;

        // 自定义设置面板：独立子窗口贴主窗下方弹出，主窗高度/内容不动
        _customPanel = new CustomizePanelWindow(_ctx);
        _customPanel.CollapseRequested += () => HideCustomPanel();
        LocationChanged += (_, _) => PositionCustomPanel();

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ApplyAutoScale();
        GoTo(0);
    }

    private void OnPageStateChanged()
    {
        // 简单状态刷新（保留事件接口）
    }

    /// <summary>
    /// 静默更新入口（由 App 在 /update 模式下调用）：不显示窗口，
    /// 按注册表已有安装目录就地升级，进度写入临时文件供主程序轮询，返回退出码（0=成功）。
    /// </summary>
    public async Task<int> RunSilentUpdateAsync(int parentPid)
    {
        _silentUpdate = true;
        SilentUpdateProgress.Reset();
        SilentUpdateProgress.Log("静默更新开始");

        // 等待所有主程序进程退出，否则备份目录移动会因文件占用失败
        if (!await WaitForMainAppExitAsync(parentPid, TimeSpan.FromSeconds(30)))
        {
            SilentUpdateProgress.Log($"等待主程序退出超时 (pid={parentPid})，中止更新");
            _silentExitCode = 5;
            return _silentExitCode;
        }

        var dir = RegistryHelper.ReadInstalledDir();
        if (string.IsNullOrWhiteSpace(dir) || !PathValidator.IsExistingInstall(dir))
        {
            SilentUpdateProgress.Log($"未找到已有安装目录: {dir ?? "(null)"}，中止更新");
            return 1;
        }

        _ctx.TargetDir = dir;
        SilentUpdateProgress.Log($"目标目录: {dir}");

        _installStarted = true;
        await StartInstallAsync();
        return _silentExitCode;
    }

    /// <summary>
    /// 等待所有主程序进程退出。只等发起进程不够——同目录下的其他实例同样会占用文件；
    /// 超时后先请求关闭窗口，仍有残留则强制结束，避免更新被无限阻塞。
    /// </summary>
    private static async Task<bool> WaitForMainAppExitAsync(int parentPid, TimeSpan timeout)
    {
        LogMainAppProcesses("等待前");

        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (!IsMainAppRunning()) return true;
            await Task.Delay(200);
        }

        // 超时：先请求正常关闭，再强制结束残留进程
        SilentUpdateProgress.Log("等待主程序退出超时，请求关闭窗口");
        RequestCloseMainApps(parentPid);
        await Task.Delay(3000);

        if (!IsMainAppRunning()) return true;

        SilentUpdateProgress.Log("仍有残留主程序，强制结束");
        KillMainApps(parentPid);
        await Task.Delay(1000);

        return !IsMainAppRunning();
    }

    /// <summary>记录当前主程序进程，便于定位占用来源。</summary>
    private static void LogMainAppProcesses(string stage)
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("HITAPEX"))
            {
                using (p)
                {
                    if (p.Id == Environment.ProcessId) continue;
                    string path;
                    try { path = p.MainModule?.FileName ?? "(unknown)"; }
                    catch (Exception) { path = "(无法读取路径)"; }
                    SilentUpdateProgress.Log($"{stage} 主程序进程: pid={p.Id}, path={path}");
                }
            }
        }
        catch (Exception ex)
        {
            SilentUpdateProgress.Log($"枚举主程序进程失败: {ex.Message}");
        }
    }

    /// <summary>请求主程序窗口正常关闭。</summary>
    private static void RequestCloseMainApps(int excludePid)
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("HITAPEX"))
            {
                using (p)
                {
                    if (p.Id == Environment.ProcessId || p.Id == excludePid) continue;
                    try { p.CloseMainWindow(); }
                    catch (Exception) { }
                }
            }
        }
        catch (Exception ex)
        {
            SilentUpdateProgress.Log($"请求关闭主程序失败: {ex.Message}");
        }
    }

    /// <summary>强制结束残留主程序。</summary>
    private static void KillMainApps(int excludePid)
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("HITAPEX"))
            {
                using (p)
                {
                    if (p.Id == Environment.ProcessId || p.Id == excludePid) continue;
                    try
                    {
                        p.Kill(entireProcessTree: true);
                        SilentUpdateProgress.Log($"已结束主程序 pid={p.Id}");
                    }
                    catch (Exception ex)
                    {
                        SilentUpdateProgress.Log($"结束主程序 pid={p.Id} 失败: {ex.Message}");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            SilentUpdateProgress.Log($"强制结束主程序失败: {ex.Message}");
        }
    }

    /// <summary>
    /// 当前工作目录若位于目标安装目录内，切换到临时目录。
    /// Windows 不允许重命名任何进程的当前目录，否则备份改名会报“被占用/拒绝访问”。
    /// </summary>
    private static void EnsureWorkingDirectoryOutside(string targetDir)
    {
        try
        {
            var cwd = Path.GetFullPath(Directory.GetCurrentDirectory())
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var target = Path.GetFullPath(targetDir)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

            if (string.Equals(cwd, target, StringComparison.OrdinalIgnoreCase)
                || cwd.StartsWith(target + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                var temp = Path.GetTempPath();
                Directory.SetCurrentDirectory(temp);
                SilentUpdateProgress.Log($"工作目录在安装目录内，已切换: {cwd} -> {temp}");
            }
        }
        catch (Exception ex)
        {
            SilentUpdateProgress.Log($"检查工作目录失败: {ex.Message}");
        }
    }

    /// <summary>
    /// 备份旧安装；占用类异常重试若干次（杀软扫描、进程退出收尾都可能短暂占用）。
    /// 最终失败时记录仍被占用的文件，便于定位。
    /// </summary>
    private static async Task<BackupManager?> BackupExistingWithRetryAsync(string targetDir, InstallManifest manifest)
    {
        const int attempts = 3;

        for (var i = 1; ; i++)
        {
            try
            {
                return await Task.Run(() => BackupManager.BackupExisting(targetDir, manifest));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                SilentUpdateProgress.Log($"备份失败(第 {i}/{attempts} 次): {ex.Message}");
                if (i >= attempts)
                {
                    LogLockedFiles(targetDir);
                    throw;
                }

                await Task.Delay(800);
            }
        }
    }

    /// <summary>以独占方式逐个试开文件，记录仍被占用的文件。</summary>
    private static void LogLockedFiles(string dir)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                try
                {
                    using var _ = new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                }
                catch (IOException)
                {
                    SilentUpdateProgress.Log($"文件被占用: {file}");
                }
                catch (Exception)
                {
                    // 权限等原因无法判断，忽略
                }
            }
        }
        catch (Exception ex)
        {
            SilentUpdateProgress.Log($"检测占用文件失败: {ex.Message}");
        }
    }

    /// <summary>是否仍有 HITAPEX 主程序进程在运行。</summary>
    internal static bool IsMainAppRunning()
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("HITAPEX"))
            {
                using (p)
                {
                    if (p.Id != Environment.ProcessId) return true;
                }
            }
        }
        catch (Exception ex)
        {
            SilentUpdateProgress.Log($"检测主程序进程失败: {ex.Message}");
        }

        return false;
    }

    // ═══════════════════════════════════════════════════════════════
    // 页面流转
    // ═══════════════════════════════════════════════════════════════

    private void OnInstallRequested()
    {
        if (_installStarted) return;

        // 以实际目标目录的校验结果为准，不再依赖自定义面板是否展开过（P0-6）
        if (!TryValidateTargetDir(out var validation, out var message))
        {
            InfoDialog(message);
            return;
        }

        _ctx.TargetDir = validation.NormalizedPath ?? _ctx.TargetDir;

        // 主程序运行中会占用安装目录文件，先提示强制退出
        if (IsMainAppRunning())
        {
            ShowRunningAppDialog();
            return;
        }

        // 立即收起自定义设置面板（无动画复位）
        HideCustomPanel(animated: false);
        GoTo(1); // Progress
        _ = StartInstallAsync();
    }

    /// <summary>
    /// 用 PathValidator 校验当前目标目录（含磁盘空间）。
    /// 向导入口与静默更新都必须经过这里，面板的 PathOk 只用于 UI 提示。
    /// </summary>
    private bool TryValidateTargetDir(out PathValidationResult validation, out string message)
    {
        validation = PathValidator.Validate(_ctx.TargetDir, GetRequiredBytes());
        if (validation.IsValid)
        {
            message = string.Empty;
            return true;
        }

        message = LocalizationService.Instance.Format(
            validation.ErrorKey ?? "Setup.ErrInvalidChars", validation.ErrorArg);
        return false;
    }

    /// <summary>payload 解压后的总字节数；无法读取时返回 0（仅跳过空间预检）。</summary>
    private static long GetRequiredBytes()
    {
        try
        {
            using var package = PayloadReader.OpenPackage();
            return package == null ? 0 : FileInstaller.GetTotalBytes(package) ?? 0;
        }
        catch (Exception)
        {
            return 0;
        }
    }

    // ═══════════════════════════════════════════════════════════════
    // 自定义设置：独立无边框子窗口贴在主窗口正下方（主窗高度/内容不动）
    // ═══════════════════════════════════════════════════════════════

    private void ToggleCustomizeHost()
    {
        if (_customPanel!.IsVisible) HideCustomPanel();
        else ShowCustomPanel();
    }

    private void ShowCustomPanel()
    {
        var scale = RootLayout.LayoutTransform is ScaleTransform st && st.ScaleY > 0 ? st.ScaleY : 1.0;
        var work = GetMonitorWorkAreaDips(this);

        _customPanel!.ApplyScale(scale);
        _customPanel.Width = Math.Min(ActualWidth, work.Width);
        _customPanel.Height = 0;
        _customPanel.Opacity = 0;
        _customPanel.Show();
        var targetH = _customPanel.MeasurePanelHeight();
        PositionCustomPanel();

        _customPanel.BeginAnimation(HeightProperty, new DoubleAnimation(0, targetH, TimeSpan.FromMilliseconds(220))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        });
        _customPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        (_pages[0] as WelcomePage)?.SetCustomizeExpanded(true);
    }

    private void HideCustomPanel(bool animated = true)
    {
        if (_customPanel == null || !_customPanel.IsVisible) return;

        void Done()
        {
            _customPanel!.Hide();
            _customPanel.BeginAnimation(HeightProperty, null);
            _customPanel.BeginAnimation(OpacityProperty, null);
        }

        if (!animated)
        {
            Done();
            (_pages[0] as WelcomePage)?.SetCustomizeExpanded(false);
            return;
        }

        var hAnim = new DoubleAnimation(_customPanel.ActualHeight, 0, TimeSpan.FromMilliseconds(180))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        hAnim.Completed += (_, _) => Done();
        _customPanel.BeginAnimation(HeightProperty, hAnim);
        _customPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(180)));
        (_pages[0] as WelcomePage)?.SetCustomizeExpanded(false);
    }

    /// <summary>子窗口跟随主窗：底边对齐主窗下沿；越界时上移并左右夹紧在工作区内</summary>
    private void PositionCustomPanel()
    {
        if (_customPanel == null || !_customPanel.IsVisible) return;

        var pt = PointToScreen(new Point(0, 0));
        var work = GetMonitorWorkAreaDips(this);
        var panelH = _customPanel.ActualHeight > 0 ? _customPanel.ActualHeight : _customPanel.MeasurePanelHeight();

        var top = pt.Y + ActualHeight;
        _customPanel.Top = top + panelH > work.Bottom ? Math.Max(work.Top, top - panelH) : top;
        _customPanel.Left = Math.Max(work.Left, Math.Min(pt.X, work.Right - _customPanel.Width));
    }

    private void GoTo(int index)
    {
        if (index < 0 || index >= _pages.Count) return;
        _index = index;
        var page = (UserControl)_pages[index];
        PageHost.Content = page;
        FadeIn(page);
        _pages[index].OnEntered();
    }

    private static void FadeIn(FrameworkElement element)
    {
        element.Opacity = 0;
        var animation = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        element.BeginAnimation(UIElement.OpacityProperty, animation);
    }

    private void MinimizeBtn_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    /// <summary>右上角关闭按钮：安装中忽略，其余直接关闭</summary>
    private void TitleCloseBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_installing) return;
        Close();
    }

    /// <summary>
    /// 整窗拖动：无标题栏，空白背景区域按下即可拖窗；按钮/勾选框/输入框等交互控件不参与拖动。
    /// </summary>
    private void RootLayout_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 1 || e.LeftButton != MouseButtonState.Pressed) return;
        if (WizardDialog.Visibility == Visibility.Visible) return;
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
                or System.Windows.Controls.Primitives.TextBoxBase
                or System.Windows.Controls.Primitives.ScrollBar)
            {
                return true;
            }

            source = VisualTreeHelper.GetParent(source);
        }

        return false;
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        // 静默更新由程序自身控制窗口生命周期，不阻塞关闭
        if (_installing && !_silentUpdate)
        {
            e.Cancel = true; // 安装中禁止关闭
            return;
        }
        _customPanel?.Close();
    }

    // ═══════════════════════════════════════════════════════════════
    // 弹窗（复用 ModalDialog）
    // ═══════════════════════════════════════════════════════════════

    private void ShowError(string message, bool restored)
    {
        var text = restored
            ? $"{message}\n\n{LocalizationService.Instance["Setup.Error.Restored"]}"
            : message;

        WizardDialog.Title = LocalizationService.Instance["Setup.Error.Title"];
        WizardDialog.DialogContent = CreateDialogText(text);
        WizardDialog.ClearButtons();
        WizardDialog.AddButton(LocalizationService.Instance["Setup.OK"], (_, _) =>
        {
            WizardDialog.Hide();
            GoTo(0); // 回到欢迎页重试
        }, isPrimary: true);
        WizardDialog.Show();
    }

    private void InfoDialog(string message)
    {
        WizardDialog.Title = LocalizationService.Instance["Setup.Info"];
        WizardDialog.DialogContent = CreateDialogText(message);
        WizardDialog.ClearButtons();
        WizardDialog.AddButton(LocalizationService.Instance["Setup.OK"], (_, _) => WizardDialog.Hide(), isPrimary: true);
        WizardDialog.Show();
    }

    /// <summary>主程序正在运行：提示强制退出或取消安装</summary>
    private void ShowRunningAppDialog()
    {
        WizardDialog.Title = LocalizationService.Instance["Setup.Running.Title"];
        WizardDialog.DialogContent = CreateRunningDialogText(LocalizationService.Instance["Setup.Running.Message"]);
        WizardDialog.ClearButtons();
        WizardDialog.AddButton(LocalizationService.Instance["Setup.Running.ForceExit"], (_, _) =>
        {
            WizardDialog.Hide();
            _ = ForceExitAndInstallAsync();
        }, isPrimary: true);
        WizardDialog.AddButton(LocalizationService.Instance["Setup.Running.Cancel"], (_, _) => WizardDialog.Hide());
        WizardDialog.Show();
    }

    /// <summary>运行中提示文案：Orbitron 22px，产品名 HITAPEX 加粗</summary>
    private TextBlock CreateRunningDialogText(string message)
    {
        var text = new TextBlock
        {
            FontFamily = (FontFamily)FindResource("OrbitronFont"),
            FontSize = 22,
            Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };

        const string brand = "HITAPEX";
        var index = message.IndexOf(brand, StringComparison.Ordinal);
        if (index < 0)
        {
            text.Inlines.Add(new Run(message));
            return text;
        }

        if (index > 0)
            text.Inlines.Add(new Run(message[..index]));

        text.Inlines.Add(new Run(brand) { FontWeight = FontWeights.Bold });

        var tail = message[(index + brand.Length)..];
        if (tail.Length > 0)
            text.Inlines.Add(new Run(tail));

        return text;
    }

    /// <summary>强制结束主程序进程，等待文件句柄释放后继续安装</summary>
    private async Task ForceExitAndInstallAsync()
    {
        KillMainApps(excludePid: 0);

        for (var i = 0; i < 30 && IsMainAppRunning(); i++)
            await Task.Delay(100);

        if (IsMainAppRunning())
        {
            // 仍未退出（权限等原因）：重新提示
            ShowRunningAppDialog();
            return;
        }

        HideCustomPanel(animated: false);
        GoTo(1); // Progress
        await StartInstallAsync();
    }

    private static TextBlock CreateDialogText(string message) => new()
    {
        Text = message,
        TextWrapping = TextWrapping.Wrap,
        FontSize = 15,
        Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
        VerticalAlignment = VerticalAlignment.Center
    };

    // ═══════════════════════════════════════════════════════════════
    // 安装执行
    // ═══════════════════════════════════════════════════════════════

    private void FinishWizard(bool launchApp)
    {
        if (launchApp)
        {
            var exe = Path.Combine(_ctx.TargetDir, "HITAPEX.exe");
            try
            {
                // ShellExecute：主程序 requireAdministrator，会触发 UAC 提权启动
                Process.Start(new ProcessStartInfo { FileName = exe, UseShellExecute = true });
            }
            catch (Exception)
            {
                // 用户取消 UAC 或启动失败：不阻塞退出
            }
        }
        Close();
    }

    private async Task StartInstallAsync()
    {
        // 最终复核：向导与静默更新都必须在解压前再校验一次目标目录（P0-6）
        if (!TryValidateTargetDir(out var validation, out var validationMessage))
        {
            if (_silentUpdate)
            {
                _silentExitCode = 4;
                SilentUpdateProgress.Log($"目标目录校验失败: {validationMessage}");
                SilentUpdateProgress.Write(100);
                Close();
                return;
            }

            ShowError(validationMessage, restored: false);
            return;
        }

        if (!string.IsNullOrEmpty(validation.NormalizedPath))
            _ctx.TargetDir = validation.NormalizedPath;

        _installStarted = true;
        _installing = true;
        var succeeded = false;

        _ctx.ProgressPct = 0;
        _ctx.ProgressFile = string.Empty;
        _ctx.Cancellation = new CancellationTokenSource();
        var token = _ctx.Cancellation.Token;

        // 静默更新：回调在后台解压线程直接执行（只写进度文件），避免向 UI Dispatcher
        // 投递数千次回调导致队列洪泛、渲染饿死（进度条停滞 + 忙光标）；
        // 向导模式：保持 Progress<T> 封送到 UI 线程更新进度页。
        var progress = _silentUpdate
            ? (IProgress<InstallProgress>)new SilentThreadProgress(OnSilentProgress)
            : new Progress<InstallProgress>(p =>
            {
                _ctx.ProgressPct = p.Percent;
                _ctx.ProgressFile = p.CurrentFile;
            });

        BackupManager? backup = null;
        InstallManifest? installed = null;
        var targetDir = _ctx.TargetDir;
        try
        {
            using var package = PayloadReader.OpenPackage();
            if (package == null)
            {
                // 静默模式不允许任何弹窗，只写日志并回传失败退出码
                if (_silentUpdate)
                {
                    _silentExitCode = 3;
                    _installing = false;
                    SilentUpdateProgress.Log("payload 缺失，静默更新中止");
                    SilentUpdateProgress.Write(100);
                    Close();
                    return;
                }

                ShowError(LocalizationService.Instance["Setup.ErrNoPayload"], restored: false);
                return;
            }

            var manifest = InstallManifest.FromPackage(package);
            EnsureWorkingDirectoryOutside(targetDir);
            backup = await BackupExistingWithRetryAsync(targetDir, manifest);

            if (_silentUpdate)
                SilentUpdateProgress.Log(backup != null ? $"备份完成: {backup}" : "无旧版，全新安装");

            // 解压引擎放后台线程：ZipArchive/FileStream 的 ReadAsync 是同步完成的，
            // 直接 await 会占满 UI 线程导致进度回调无处执行、进度窗停滞。
            var result = await Task.Run(() => FileInstaller.InstallAsync(package, targetDir, progress, token, backup));

            if (result.Cancelled)
            {
                var recovered = backup?.Restore() == true;

                _installing = false;
                _installStarted = false;

                // 静默模式不允许任何弹窗，只写日志并回传失败退出码
                if (_silentUpdate)
                {
                    _silentExitCode = 2;
                    SilentUpdateProgress.Log($"静默更新被取消，已还原={recovered}");
                    SilentUpdateProgress.Write(100);
                    Close();
                    return;
                }

                InfoDialog(LocalizationService.Instance["Setup.Cancelled.Message"]);
                GoTo(0);
                return;
            }

            if (!result.Success)
            {
                var restored = backup?.Restore() == true;
                if (_silentUpdate)
                {
                    _silentExitCode = 2;
                    _installing = false;
                    SilentUpdateProgress.Log($"安装失败: {result.Error} (已还原={restored})");
                    SilentUpdateProgress.Write(100);
                    Close();
                    return;
                }
                var error = (result.Error ?? "Setup.ErrUnknown").Split(':', 2);
                ShowError(LocalizationService.Instance.Format(error[0], error.Length > 1 ? error[1] : ""), restored);
                return;
            }

            // ── 安装完成收尾：桌面/开始菜单快捷方式 / 卸载入口 / 自启动 ──
            installed = manifest;
            var exePath = Path.Combine(targetDir, InstallManifest.MainExe);

            if (_ctx.DesktopShortcut)
                ShortcutHelper.CreateDesktopShortcut(exePath);
            if (_ctx.TaskbarShortcut)
                ShortcutHelper.PinToTaskbar(exePath);

            var uninstallExe = Path.Combine(targetDir, InstallManifest.Uninstaller);
            RegistryHelper.WriteUninstallEntry(targetDir, uninstallExe, _ctx.Version, manifest);
            installed = null; // 已提交，此后的 UI 错误不得删除已安装文件
            var completedBackup = backup;
            backup = null;
            if (completedBackup != null) await Task.Run(completedBackup.Commit);

            if (_ctx.AutoStart)
            {
                // 自启动统一走登录计划任务（RL HIGHEST，免UAC提权启动主程序）
                try
                {
                    ScheduledTaskHelper.Enable(exePath);
                }
                catch (Exception)
                {
                }
            }

            _installing = false;
            if (_silentUpdate)
            {
                succeeded = true;
                _silentExitCode = 0;
                SilentUpdateProgress.Log("静默更新完成");
                SilentUpdateProgress.Write(100);
                Close();
                return;
            }

            // 真实解压通常 1 秒内完成：等待显示进度平滑走满，保证安装过程可观察
            if (_pages.Count > 1 && _pages[1] is ProgressPage progressPage)
                await progressPage.WaitForDisplayCompleteAsync();

            succeeded = true;
            GoTo(2); // Complete
        }
        catch (Exception ex)
        {
            if (installed != null)
            {
                try { installed.RollbackInstall(targetDir); }
                catch (Exception cleanup) { SilentUpdateProgress.Log(cleanup.Message); }
            }
            var restored = backup?.Restore() == true;

            _installing = false;
            _installStarted = false;
            if (_silentUpdate)
            {
                _silentExitCode = 3;
                SilentUpdateProgress.Log($"静默更新异常: {ex}");
                SilentUpdateProgress.Write(100);
                Close();
                return;
            }
            ShowError(ex is InvalidDataException
                ? LocalizationService.Instance["Setup.ErrBadEntry"]
                : LocalizationService.Instance.Format("Setup.ErrUnknown", ex.Message), restored);
        }
        finally
        {
            // P0-7：任何失败/异常路径都必须复位状态，
            // 否则窗口无法关闭、也无法再次触发安装。
            _installing = false;
            if (!succeeded)
                _installStarted = false;
        }
    }

    // ═══════════════════════════════════════════════════════════════
    // 高分屏/显示缩放适配（照搬主程序模式）
    // ═══════════════════════════════════════════════════════════════

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (HwndSource.FromHwnd(hwnd) is { } source)
            source.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_DISPLAYCHANGE = 0x007E;
        const int WM_DPICHANGED = 0x02E0;

        if (msg == WM_DPICHANGED || msg == WM_DISPLAYCHANGE)
            Dispatcher.BeginInvoke(ApplyAutoScale);

        return IntPtr.Zero;
    }

    private void ApplyAutoScale()
    {
        if (RootLayout == null) return;

        const double ScaleMargin = 20;
        var work = GetMonitorWorkAreaDips(this);
        if (work.Width <= 0 || work.Height <= 0) return;

        double availW = Math.Max(1, work.Width - ScaleMargin * 2);
        double availH = Math.Max(1, work.Height - ScaleMargin * 2);
        double scale = Math.Min(availW / DesignWidth, availH / DesignHeight);
        scale = Math.Min(1.0, Math.Max(0.1, scale));

        RootLayout.LayoutTransform = new ScaleTransform(scale, scale);
        Width = DesignWidth * scale;
        Height = DesignHeight * scale;
        Left = work.Left + (work.Width - Width) / 2;
        Top = work.Top + (work.Height - Height) / 2;
    }

    internal static Rect GetMonitorWorkAreaDips(Window window)
    {
        var dpi = VisualTreeHelper.GetDpi(window);
        double sx = dpi.DpiScaleX > 0 ? dpi.DpiScaleX : 1.0;
        double sy = dpi.DpiScaleY > 0 ? dpi.DpiScaleY : 1.0;

        var hMonitor = MonitorFromWindow(new WindowInteropHelper(window).Handle, 2);
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        bool ok = GetMonitorInfo(hMonitor, ref info);
        RECT rc = ok ? info.rcWork : info.rcMonitor;

        return new Rect(rc.Left / sx, rc.Top / sy, (rc.Right - rc.Left) / sx, (rc.Bottom - rc.Top) / sy);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr handle, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);
}