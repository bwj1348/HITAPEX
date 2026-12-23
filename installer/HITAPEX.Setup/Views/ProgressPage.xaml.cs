using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HITAPEX.Setup.Models;

namespace HITAPEX.Setup.Views;

public partial class ProgressPage : UserControl, IWizardPage
{
    private const double BarWidth = 315;

    /// <summary>显示进度增长速度（%/秒）：真实解压常 1 秒内完成，放慢显示以便观察</summary>
    private const double DisplaySpeedPerSecond = 20;

    /// <summary>背景轮播图（底盘 / 方向盘 / 踏板）</summary>
    private static readonly string[] Slides = { "base.png", "steeringwheel.png", "pedal.png" };

    private readonly InstallContext _ctx;
    private readonly DispatcherTimer _slideTimer;
    private readonly DispatcherTimer _displayTimer;
    private readonly ImageSource[] _slideImages;
    private int _slideIndex;

    private double _targetPct;
    private double _displayedPct;
    private TaskCompletionSource? _displayFullTcs;

    public ProgressPage(InstallContext ctx)
    {
        InitializeComponent();
        _ctx = ctx;

        // 预解码并冻结轮播图与静态底图，避免首次显示/切换时在渲染线程解码造成卡顿
        _slideImages = Slides.Select(LoadSlide).ToArray();
        RadialBackdrop.Source = LoadSlide("Radial.png");

        _slideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _slideTimer.Tick += (_, _) => AdvanceSlide();

        _displayTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
        _displayTimer.Tick += (_, _) => TickDisplay();

        BuildStripes();
        _targetPct = Math.Clamp(_ctx.ProgressPct, 0, 100);
        ApplyDisplayed();

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    public bool CanGoNext => false;

    // 进度由宿主推进，无内部状态变化，空实现保持接口统一
    event Action? IWizardPage.StateChanged { add { } remove { } }

    public void OnEntered()
    {
        // 进度由宿主异步推进（InstallContext.ProgressPct / ProgressFile）
    }

    /// <summary>等待显示进度走满 100%（安装完成后由宿主调用，保证进度过程可观察）</summary>
    public async Task WaitForDisplayCompleteAsync()
    {
        if (_displayedPct >= 100) return;

        _displayFullTcs ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tcs = _displayFullTcs;

        // 兜底超时按当前显示速度计算（剩余百分比 / 速度）+ 3 秒余量，
        // 避免固定超时在放慢显示速度后提前结束进度
        var remain = Math.Max(0, 100 - _displayedPct);
        var timeout = TimeSpan.FromSeconds(remain / DisplaySpeedPerSecond + 3);

        if (await Task.WhenAny(tcs.Task, Task.Delay(timeout)) != tcs.Task)
        {
            // 超时兜底：直接补满，避免卡住流程
            _displayedPct = 100;
            ApplyDisplayed();
            _displayTimer.Stop();
            tcs.TrySetResult();
        }

        // 让 100% 状态短暂可见后再切换完成页
        await Task.Delay(250);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _ctx.PropertyChanged -= OnContextChanged;
        _ctx.PropertyChanged += OnContextChanged;

        _targetPct = Math.Clamp(_ctx.ProgressPct, 0, 100);
        _displayedPct = 0;
        _displayFullTcs = null;
        ApplyDisplayed();
        _displayTimer.Start();

        ResetSlides();
        _slideTimer.Start();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _ctx.PropertyChanged -= OnContextChanged;
        _slideTimer.Stop();
        _displayTimer.Stop();
    }

    private void OnContextChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(InstallContext.ProgressPct))
            UpdateProgress(_ctx.ProgressPct);
    }

    /// <summary>记录真实进度目标（显示值按固定速度追赶）</summary>
    private void UpdateProgress(double percent)
    {
        _targetPct = Math.Clamp(percent, 0, 100);
        if (_targetPct < _displayedPct)
            _displayedPct = _targetPct;
    }

    private void TickDisplay()
    {
        if (_displayedPct < _targetPct)
        {
            _displayedPct = Math.Min(_targetPct,
                _displayedPct + DisplaySpeedPerSecond * _displayTimer.Interval.TotalSeconds);
            ApplyDisplayed();
        }

        if (_displayedPct >= 100 && _targetPct >= 100)
        {
            _displayTimer.Stop();
            _displayFullTcs?.TrySetResult();
        }
    }

    /// <summary>绿色已安装段 + 红色未安装段，按显示百分比分配宽度（宽度吸附到物理像素，避免边缘发虚）</summary>
    private void ApplyDisplayed()
    {
        var raw = BarWidth * _displayedPct / 100.0;
        var dpi = GetDpiScaleX();
        var filled = dpi > 0 ? Math.Round(raw * dpi) / dpi : raw;

        GreenBar.Width = filled;
        RedBar.Width = BarWidth - filled;
        PercentText.Text = $"{_displayedPct:0}%";
    }

    private double GetDpiScaleX()
    {
        var source = PresentationSource.FromVisual(this);
        return source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
    }

    // ═══════════════════════════════════════════════════════════════
    // 背景轮播（3 秒切换：250ms 淡出到透明，换图后 300ms 从透明淡入）
    // ═══════════════════════════════════════════════════════════════

    private void ResetSlides()
    {
        _slideIndex = 0;
        SlideBack.BeginAnimation(UIElement.OpacityProperty, null);
        SlideBack.Opacity = 1;
        SlideBack.Source = _slideImages[0];
    }

    /// <summary>淡出到透明 → 换图 → 从透明淡入，避免两张图叠化时出现重影</summary>
    private void AdvanceSlide()
    {
        _slideIndex = (_slideIndex + 1) % Slides.Length;

        var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(250))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            SlideBack.Source = _slideImages[_slideIndex];

            var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            SlideBack.BeginAnimation(UIElement.OpacityProperty, fadeIn);
        };
        SlideBack.BeginAnimation(UIElement.OpacityProperty, fadeOut);
    }

    private static ImageSource LoadSlide(string file)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.UriSource = new Uri($"pack://application:,,,/Assets/{file}", UriKind.Absolute);
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    // ═══════════════════════════════════════════════════════════════
    // 进度条斜纹覆盖层（按 SVG 的平行四边形周期生成，30% 白色）
    // ═══════════════════════════════════════════════════════════════

    private void BuildStripes()
    {
        const double period = 7.2695;
        const double firstLeft = -3.6328;
        const double stripeWidth = 4.0908;
        const double topOffset = 6.818;

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            for (var n = 0; n * period < BarWidth + period * 2; n++)
            {
                var bottomLeft = firstLeft + n * period;
                var bottomRight = bottomLeft + stripeWidth;
                var topLeft = bottomLeft + topOffset;
                var topRight = topLeft + stripeWidth;

                ctx.BeginFigure(new Point(bottomRight, 10), true, true);
                ctx.LineTo(new Point(bottomLeft, 10), true, false);
                ctx.LineTo(new Point(topLeft, 2), true, false);
                ctx.LineTo(new Point(topRight, 2), true, false);
            }
        }

        geometry.Freeze();
        StripeOverlay.Data = geometry;
        StripeOverlay.Clip = new RectangleGeometry(new Rect(0, 0, BarWidth, 12));
    }
}
