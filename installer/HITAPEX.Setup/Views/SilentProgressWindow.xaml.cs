using System;
using System.IO;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace HITAPEX.Setup.Views;

/// <summary>
/// 静默更新迷你进度窗：/update 模式下显示安装真实进度。
/// 进度数据由自身 DispatcherTimer 轮询进度文件获得（后台解压线程只写文件，
/// 不向 UI 投递回调），避免 Dispatcher 队列洪泛导致渲染饿死。
/// </summary>
public partial class SilentProgressWindow : Window
{
    private readonly DispatcherTimer _timer;

    public SilentProgressWindow()
    {
        InitializeComponent();
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _timer.Tick += (_, _) => PollProgressFile();
        _timer.Start();
        Unloaded += (_, _) => _timer.Stop();
    }

    /// <summary>轮询安装器写入的进度文件。</summary>
    private void PollProgressFile()
    {
        try
        {
            var file = Path.Combine(Path.GetTempPath(), "hxp_update_progress.txt");
            if (!File.Exists(file)) return;
            if (int.TryParse(File.ReadAllText(file), out var v))
                SetProgress(Math.Clamp(v, 0, 100));
        }
        catch (Exception)
        {
            // 文件正在写入（非原子覆盖）等瞬时情况忽略，下一拍再读
        }
    }

    private void SetProgress(double v)
    {
        // 平滑过渡到目标值，让快速安装时进度也能被肉眼感知
        Bar.BeginAnimation(RangeBase.ValueProperty,
            new DoubleAnimation(v, TimeSpan.FromMilliseconds(150))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        PercentText.Text = $"{(int)Math.Round(v)}%";
    }
}