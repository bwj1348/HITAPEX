using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HITAPEX.Views.DeviceParameters;

/// <summary>
/// 力反馈映射曲线弹窗：五个预设曲线 + 自定义曲线，通过拖动坐标系中的控制点调整映射关系。
/// 曲线点约束参考 HITAPEXParamTool 的力回馈线性页：原点固定 (0,0)、末点 X 固定 100%、
/// 相邻点 X 间距 ≥ 5%、Y 严格非递减。
/// </summary>
public partial class FfbCurvePopup : UserControl
{
    // ═══════════════════════════════════════════
    // 曲线约束常量
    // ═══════════════════════════════════════════

    /// <summary>可拖动控制点数量（协议固定 5 点，原点隐含）</summary>
    private const int PointCount = 5;

    /// <summary>固定原点坐标</summary>
    private const int OriginX = 0;
    private const int OriginY = 0;

    /// <summary>相邻控制点最小 X 间距（%）</summary>
    private const int MinXGap = 5;

    /// <summary>末点固定的 X 值（%）</summary>
    private const int LastPointX = 100;

    // ═══════════════════════════════════════════
    // 绘图区坐标常量（Canvas 内绘图区 720×369）
    // ═══════════════════════════════════════════

    private const double PlotLeft = 70.5;
    private const double PlotTop = 12.5;
    private const double PlotRight = 790.5;
    private const double PlotBottom = 381.5;

    // ═══════════════════════════════════════════
    // 状态
    // ═══════════════════════════════════════════

    /// <summary>控制点 X（输入 %），按 0-100 递增</summary>
    private readonly int[] _xs = { 20, 40, 60, 80, 100 };

    /// <summary>控制点 Y（输出 %），非递减</summary>
    private readonly int[] _ys = { 20, 40, 60, 80, 100 };

    /// <summary>当前选中的曲线：1-5 为预设，6 为自定义</summary>
    private int _selectedPreset = 1;

    /// <summary>正在拖拽的控制点索引，-1 表示未拖拽</summary>
    private int _dragIndex = -1;

    /// <summary>拖拽过程中该点的浮点逻辑坐标（松手时才把数值取整）</summary>
    private double _dragX;
    private double _dragY;

    /// <summary>松手后仍按浮点位置显示的点（数值已取整，避免点位回弹）</summary>
    private readonly bool[] _displaySet = new bool[PointCount];
    private readonly double[] _displayXs = new double[PointCount];
    private readonly double[] _displayYs = new double[PointCount];

    /// <summary>数据点标记直径（含描边圆环）</summary>
    private const double DotSize = 23;

    /// <summary>曲线在数据点两侧的断开距离（像素），与设计稿一致</summary>
    private const double CurveGap = 10;

    private readonly Canvas[] _dots;

    /// <summary>六个预设按钮的边框路径缓存（下标 1-6）</summary>
    private readonly System.Windows.Shapes.Path?[] _presetBorders = new System.Windows.Shapes.Path?[7];

    /// <summary>已应用到按钮上的选中项，避免重复刷新样式</summary>
    private int _appliedPreset = -1;

    /// <summary>五个预设曲线的 Y 值（X 均为 20/40/60/80/100）</summary>
    private static readonly int[][] PresetYs =
    {
        new[] { 20, 40, 60, 80, 100 },   // 线性
        new[] { 4, 16, 36, 64, 100 },    // 渐进
        new[] { 45, 63, 77, 89, 100 },   // 缓和
        new[] { 10, 35, 65, 90, 100 },   // S 形
        new[] { 5, 5, 5, 90, 100 },      // 阶梯
    };

    private const string SelectedBorderData = "M45.5 0.5V39.793L39.793 45.5H0.5V6.24023L6.20801 0.5H45.5Z";
    private const string UnselectedBorderData = "M0,0 L46,0 L46,46 L0,46 Z";

    // 预设按钮的几何与画刷全部预创建并冻结，避免拖拽过程中每次鼠标移动都重新解析路径、分配画刷
    private static readonly Geometry SelectedBorderGeometry = Freeze(Geometry.Parse(SelectedBorderData));
    private static readonly Geometry UnselectedBorderGeometry = Freeze(Geometry.Parse(UnselectedBorderData));

    private static readonly Brush SelectedBorderStroke =
        Freeze(new SolidColorBrush(Color.FromRgb(0xC6, 0x0E, 0x0E)));

    private static readonly Brush SelectedBorderFill = Freeze(new LinearGradientBrush(
        new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(0x66, 0xC6, 0x0E, 0x0E), 0),
            new GradientStop(Color.FromArgb(0x66, 0x60, 0x07, 0x07), 1)
        },
        new Point(0, 0), new Point(0, 1)));

    private static readonly Brush UnselectedBorderStroke =
        Freeze(new SolidColorBrush(Color.FromArgb(0x66, 0xEE, 0xEE, 0xEE)));

    private static readonly Brush UnselectedBorderFill =
        Freeze(new SolidColorBrush(Color.FromArgb(0x14, 0xEE, 0xEE, 0xEE)));

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    /// <summary>确认按钮点击（当前曲线已写入 <see cref="Xs"/>/<see cref="Ys"/>）</summary>
    public event EventHandler? Confirmed;

    /// <summary>取消按钮点击</summary>
    public event EventHandler? Cancelled;

    /// <summary>当前曲线的控制点 X 值</summary>
    public int[] Xs => (int[])_xs.Clone();

    /// <summary>当前曲线的控制点 Y 值</summary>
    public int[] Ys => (int[])_ys.Clone();

    public FfbCurvePopup()
    {
        InitializeComponent();

        _dots = new[] { CurvePoint1, CurvePoint2, CurvePoint3, CurvePoint4, CurvePoint5 };

        UpdatePresetSelection();
        UpdateChart();
    }

    // ═══════════════════════════════════════════
    // 显示 / 关闭
    // ═══════════════════════════════════════════

    /// <summary>显示弹窗</summary>
    public void Show() => Visibility = Visibility.Visible;

    /// <summary>隐藏弹窗</summary>
    public void Hide() => Visibility = Visibility.Collapsed;

    /// <summary>载入外部曲线（打开弹窗前调用），不合法时回退为默认直线</summary>
    public void LoadCurve(int[] xs, int[] ys)
    {
        if (xs.Length == PointCount && ys.Length == PointCount)
        {
            Array.Copy(xs, _xs, PointCount);
            Array.Copy(ys, _ys, PointCount);
            Renormalize();
        }
        else
        {
            ApplyPresetValues(1);
        }

        _selectedPreset = DetectPreset();
        Array.Clear(_displaySet);
        UpdatePresetSelection();
        UpdateChart();
    }

    private void Overlay_MouseDown(object sender, MouseButtonEventArgs e)
    {
        // 点击遮罩不关闭，避免误触丢失正在调整的曲线
        e.Handled = true;
    }

    private void ConfirmButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        Confirmed?.Invoke(this, EventArgs.Empty);
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        Cancelled?.Invoke(this, EventArgs.Empty);
    }

    // ═══════════════════════════════════════════
    // 预设曲线
    // ═══════════════════════════════════════════

    private void Preset1_Click(object sender, MouseButtonEventArgs e) => SelectPreset(1);
    private void Preset2_Click(object sender, MouseButtonEventArgs e) => SelectPreset(2);
    private void Preset3_Click(object sender, MouseButtonEventArgs e) => SelectPreset(3);
    private void Preset4_Click(object sender, MouseButtonEventArgs e) => SelectPreset(4);
    private void Preset5_Click(object sender, MouseButtonEventArgs e) => SelectPreset(5);

    /// <summary>自定义：仅切换选中态，保留当前曲线点</summary>
    private void PresetCustom_Click(object sender, MouseButtonEventArgs e)
    {
        _selectedPreset = 6;
        UpdatePresetSelection();
    }

    private void SelectPreset(int preset)
    {
        ApplyPresetValues(preset);
        Array.Clear(_displaySet);
        _selectedPreset = preset;
        HidePointToolTip();
        UpdatePresetSelection();
        UpdateChart();
    }

    /// <summary>把预设曲线的点值写入当前数组</summary>
    private void ApplyPresetValues(int preset)
    {
        var ys = PresetYs[preset - 1];
        for (var i = 0; i < PointCount; i++)
        {
            _xs[i] = (i + 1) * 20;
            _ys[i] = ys[i];
        }
    }

    /// <summary>刷新六个按钮的选中样式（选中斜切高亮，未选中方形）；选中项未变化时直接跳过</summary>
    private void UpdatePresetSelection()
    {
        if (_appliedPreset == _selectedPreset)
            return;

        _appliedPreset = _selectedPreset;

        for (var i = 1; i <= 6; i++)
        {
            var border = _presetBorders[i] ??=
                FindName($"CurvePreset{i}Border") as System.Windows.Shapes.Path;

            if (border == null)
                continue;

            var selected = i == _selectedPreset;
            border.Data = selected ? SelectedBorderGeometry : UnselectedBorderGeometry;
            border.Stroke = selected ? SelectedBorderStroke : UnselectedBorderStroke;
            border.Fill = selected ? SelectedBorderFill : UnselectedBorderFill;
        }
    }

    /// <summary>判断当前点值匹配哪个预设，匹配不到返回 6（自定义）</summary>
    private int DetectPreset()
    {
        for (var p = 0; p < PresetYs.Length; p++)
        {
            var matched = true;
            for (var i = 0; i < PointCount; i++)
            {
                if (_xs[i] != (i + 1) * 20 || _ys[i] != PresetYs[p][i])
                {
                    matched = false;
                    break;
                }
            }

            if (matched)
                return p + 1;
        }

        return 6;
    }

    // ═══════════════════════════════════════════
    // 数据点拖拽
    // ═══════════════════════════════════════════

    private void CurvePoint_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        for (var i = 0; i < PointCount; i++)
        {
            if (!ReferenceEquals(sender, _dots[i]))
                continue;

            _dragX = GetDisplayX(i);
            _dragY = GetDisplayY(i);
            _displaySet[i] = false;
            _dragIndex = i;
            _dots[i].CaptureMouse();
            e.Handled = true;
            return;
        }
    }

    private void CurvePoint_MouseMove(object sender, MouseEventArgs e)
    {
        if (_dragIndex < 0 || !ReferenceEquals(sender, _dots[_dragIndex]))
            return;

        UpdateFromDrag(e.GetPosition(CurveCanvas));
    }

    private void CurvePoint_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragIndex < 0)
            return;

        var i = _dragIndex;
        _dots[i].ReleaseMouseCapture();

        // 只把数值四舍五入为整数，点位保留松手时的浮点位置，避免松手回弹
        var (x, y) = ClampPoint(i, _dragX, _dragY);
        var xi = (int)Math.Round(x);
        var yi = (int)Math.Round(y);
        var (cx, cy) = ClampPoint(i, xi, yi);

        _xs[i] = (int)Math.Round(cx);
        _ys[i] = (int)Math.Round(cy);

        _displaySet[i] = true;
        _displayXs[i] = _dragX;
        _displayYs[i] = _dragY;
        _dragIndex = -1;

        _selectedPreset = DetectPreset();
        UpdatePresetSelection();
        UpdateChart();

        // 松手时鼠标仍在点上才继续显示，否则隐藏
        if (_dots[i].IsMouseOver)
            ShowPointToolTip(i);
        else
            HidePointToolTip();

        e.Handled = true;
    }

    /// <summary>鼠标进入数据点：显示该点的数值提示框</summary>
    private void CurvePoint_MouseEnter(object sender, MouseEventArgs e)
    {
        var i = IndexOfDot(sender);
        if (i >= 0 && _dragIndex < 0)
            ShowPointToolTip(i);
    }

    /// <summary>鼠标离开数据点：未处于拖拽时隐藏提示框</summary>
    private void CurvePoint_MouseLeave(object sender, MouseEventArgs e)
    {
        if (_dragIndex < 0)
            HidePointToolTip();
    }

    /// <summary>找到 sender 对应的数据点索引，找不到返回 -1</summary>
    private int IndexOfDot(object sender)
    {
        for (var i = 0; i < PointCount; i++)
        {
            if (ReferenceEquals(sender, _dots[i]))
                return i;
        }

        return -1;
    }

    /// <summary>在数据点下方显示数值提示框（箭头指向数据点）</summary>
    private void ShowPointToolTip(int index)
    {
        var x = (int)Math.Round(GetDisplayX(index));
        var y = (int)Math.Round(GetDisplayY(index));

        ToolTipXText.Text = $"X: {x} %";
        ToolTipYText.Text = $"Y: {y} %";

        var pt = ToPlotPoint(GetDisplayX(index), GetDisplayY(index));
        Canvas.SetLeft(PointToolTip, pt.X - 41.5);
        Canvas.SetTop(PointToolTip, pt.Y + 9);
        PointToolTip.Visibility = Visibility.Visible;
    }

    /// <summary>隐藏数值提示框</summary>
    private void HidePointToolTip()
    {
        PointToolTip.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    /// 拖拽更新：按浮点位置实时重绘（不取整），松手时才吸附到整数，避免按 7px 台阶跳动。
    /// </summary>
    private void UpdateFromDrag(Point position)
    {
        var i = _dragIndex;
        if (i < 0)
            return;

        var (logicalX, logicalY) = ToLogicalPoint(position);
        var (x, y) = ClampPoint(i, logicalX, logicalY);

        if (Math.Abs(x - _dragX) < 0.01 && Math.Abs(y - _dragY) < 0.01)
            return;

        _dragX = x;
        _dragY = y;
        UpdateChart();
        ShowPointToolTip(i);
    }

    /// <summary>
    /// 把逻辑坐标夹紧到该点的合法范围：末点 X 固定 100%，其余点与相邻点间距 ≥ MinXGap；
    /// Y 非递减，原点为下限，后一个点（末点为 100）为上限。
    /// </summary>
    private (double X, double Y) ClampPoint(int index, double x, double y)
    {
        if (index == PointCount - 1)
        {
            x = LastPointX;
        }
        else
        {
            var xMin = index == 0 ? OriginX + MinXGap : _xs[index - 1] + MinXGap;
            var xMax = Math.Max(xMin, _xs[index + 1] - MinXGap);
            x = Math.Clamp(x, xMin, xMax);
        }

        var yMin = index == 0 ? OriginY : _ys[index - 1];
        var yMax = index == PointCount - 1 ? 100 : _ys[index + 1];
        y = Math.Clamp(y, Math.Max(yMin, 0), Math.Min(100, Math.Max(yMax, yMin)));

        return (x, y);
    }

    /// <summary>逻辑坐标（0-100）→ 绘图区像素坐标</summary>
    private static Point ToPlotPoint(double x, double y)
        => new(PlotLeft + x / 100.0 * (PlotRight - PlotLeft),
               PlotBottom - y / 100.0 * (PlotBottom - PlotTop));

    /// <summary>绘图区像素坐标 → 逻辑坐标（钳制到 0-100）</summary>
    private static (double X, double Y) ToLogicalPoint(Point p)
    {
        var x = (p.X - PlotLeft) / (PlotRight - PlotLeft) * 100.0;
        var y = (PlotBottom - p.Y) / (PlotBottom - PlotTop) * 100.0;
        return (Math.Clamp(x, 0, 100), Math.Clamp(y, 0, 100));
    }

    // ═══════════════════════════════════════════
    // 曲线绘制
    // ═══════════════════════════════════════════

    /// <summary>刷新曲线、渐变填充与数据点位置</summary>
    private void UpdateChart()
    {
        var points = new List<Point>(PointCount + 1) { ToPlotPoint(OriginX, OriginY) };
        for (var i = 0; i < PointCount; i++)
            points.Add(ToPlotPoint(GetDisplayX(i), GetDisplayY(i)));

        var slopes = ComputeMonotonicSlopes(points);
        CurveLinePath.Data = BuildCurveGeometry(points, slopes, closedToBottom: false);
        CurveFillPath.Data = BuildCurveGeometry(points, slopes, closedToBottom: true);

        for (var i = 0; i < PointCount; i++)
        {
            var pt = ToPlotPoint(GetDisplayX(i), GetDisplayY(i));
            Canvas.SetLeft(_dots[i], pt.X - DotSize / 2);
            Canvas.SetTop(_dots[i], pt.Y - DotSize / 2);
        }
    }

    /// <summary>显示用 X：拖拽中的点取浮点值，松手过的点保留浮点显示，其余取整数点值</summary>
    private double GetDisplayX(int index)
        => index == _dragIndex ? _dragX
         : _displaySet[index] ? _displayXs[index]
         : _xs[index];

    /// <summary>显示用 Y：拖拽中的点取浮点值，松手过的点保留浮点显示，其余取整数点值</summary>
    private double GetDisplayY(int index)
        => index == _dragIndex ? _dragY
         : _displaySet[index] ? _displayYs[index]
         : _ys[index];

    /// <summary>
    /// 由控制点生成平滑单调曲线（Fritsch-Carlson 单调三次样条 → 三次贝塞尔）。
    /// closedToBottom 为 true 时追加到底边闭合，用于曲线下方的渐变填充；
    /// 为 false 时按设计稿在每个数据点两侧断开 <see cref="CurveGap"/> 像素。
    /// </summary>
    private static Geometry BuildCurveGeometry(IReadOnlyList<Point> points, double[] slopes, bool closedToBottom)
    {
        var geometry = new PathGeometry();
        if (points.Count < 2)
            return geometry;

        if (closedToBottom)
        {
            var figure = new PathFigure { StartPoint = points[0], IsClosed = true };
            for (var i = 0; i < points.Count - 1; i++)
            {
                var (_, c1, c2, p3) = GetSegment(points, slopes, i);
                figure.Segments.Add(new BezierSegment(c1, c2, p3, true));
            }

            figure.Segments.Add(new LineSegment(new Point(points[^1].X, PlotBottom), true));
            figure.Segments.Add(new LineSegment(new Point(points[0].X, PlotBottom), true));
            geometry.Figures.Add(figure);
            return geometry;
        }

        for (var i = 0; i < points.Count - 1; i++)
        {
            var (p0, c1, c2, p1) = GetSegment(points, slopes, i);

            // 首段从原点开始不断开，其余段两端各让出 CurveGap；末段末端断开以避让数据点
            var dx = p1.X - p0.X;
            var dy = p1.Y - p0.Y;
            var length = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
            var startGap = i == 0 ? 0 : Math.Min(0.4, CurveGap / length);
            var endGap = Math.Min(0.4, CurveGap / length);

            var (a0, a1, a2, a3) = TrimBezier(p0, c1, c2, p1, startGap, 1 - endGap);
            var figure = new PathFigure { StartPoint = a0 };
            figure.Segments.Add(new BezierSegment(a1, a2, a3, true));
            geometry.Figures.Add(figure);
        }

        return geometry;
    }

    /// <summary>取第 i 段曲线的起终点与两个贝塞尔控制点</summary>
    private static (Point P0, Point C1, Point C2, Point P1) GetSegment(IReadOnlyList<Point> points, double[] slopes, int i)
    {
        var p0 = points[i];
        var p1 = points[i + 1];
        var d = (p1.X - p0.X) / 3.0;
        return (p0, new Point(p0.X + d, p0.Y + slopes[i] * d), new Point(p1.X - d, p1.Y - slopes[i + 1] * d), p1);
    }

    /// <summary>截取三次贝塞尔曲线 [t0, t1] 区间的子曲线（De Casteljau 两次切分）</summary>
    private static (Point P0, Point C1, Point C2, Point P1) TrimBezier(Point p0, Point c1, Point c2, Point p3, double t0, double t1)
    {
        var right = SplitRight(p0, c1, c2, p3, t0);
        var u = t1 >= 1 ? 1 : (t1 - t0) / (1 - t0);
        return SplitLeft(right.P0, right.C1, right.C2, right.P1, u);
    }

    private static (Point P0, Point C1, Point C2, Point P1) SplitLeft(Point p0, Point c1, Point c2, Point p3, double t)
    {
        var p01 = Lerp(p0, c1, t);
        var p12 = Lerp(c1, c2, t);
        var p23 = Lerp(c2, p3, t);
        var p012 = Lerp(p01, p12, t);
        var p123 = Lerp(p12, p23, t);
        return (p0, p01, p012, Lerp(p012, p123, t));
    }

    private static (Point P0, Point C1, Point C2, Point P1) SplitRight(Point p0, Point c1, Point c2, Point p3, double t)
    {
        var p01 = Lerp(p0, c1, t);
        var p12 = Lerp(c1, c2, t);
        var p23 = Lerp(c2, p3, t);
        var p012 = Lerp(p01, p12, t);
        var p123 = Lerp(p12, p23, t);
        return (Lerp(p012, p123, t), p123, p23, p3);
    }

    private static Point Lerp(Point a, Point b, double t)
        => new(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t);

    /// <summary>单调三次样条斜率（相邻差分异号归零，同号取调和平均，避免过冲）</summary>
    private static double[] ComputeMonotonicSlopes(IReadOnlyList<Point> points)
    {
        var n = points.Count;
        var m = new double[n];
        var delta = new double[n - 1];

        for (var i = 0; i < n - 1; i++)
        {
            var dx = points[i + 1].X - points[i].X;
            delta[i] = Math.Abs(dx) > 1e-9 ? (points[i + 1].Y - points[i].Y) / dx : 0;
        }

        for (var i = 1; i < n - 1; i++)
        {
            if (delta[i - 1] * delta[i] <= 0)
            {
                m[i] = 0;
            }
            else
            {
                var sum = delta[i - 1] + delta[i];
                m[i] = Math.Abs(sum) > 1e-9 ? 2.0 * delta[i - 1] * delta[i] / sum : 0;
            }
        }

        m[0] = delta[0];
        m[n - 1] = delta[n - 2];

        // 水平段两侧斜率清零，保持平台
        for (var i = 0; i < n - 1; i++)
        {
            if (Math.Abs(delta[i]) < 1e-9)
            {
                m[i] = 0;
                m[i + 1] = 0;
            }
        }

        return m;
    }

    // ═══════════════════════════════════════════
    // 约束校正
    // ═══════════════════════════════════════════

    /// <summary>
    /// 全局约束校正：X 末点固定 100%、相邻间距 ≥ 5%；Y 从原点起非递减。
    /// 用于载入外部数据时保证曲线合法。
    /// </summary>
    private void Renormalize()
    {
        var iter = 0;
        bool changed;
        do
        {
            changed = false;

            for (var i = 0; i < PointCount; i++)
            {
                var min = i == 0 ? OriginX + MinXGap : _xs[i - 1] + MinXGap;
                if (_xs[i] < min)
                {
                    _xs[i] = min;
                    changed = true;
                }
            }

            if (_xs[PointCount - 1] != LastPointX)
            {
                _xs[PointCount - 1] = LastPointX;
                changed = true;
            }

            for (var i = PointCount - 2; i >= 0; i--)
            {
                var max = _xs[i + 1] - MinXGap;
                if (_xs[i] > max)
                {
                    _xs[i] = max;
                    changed = true;
                }
            }
        } while (changed && ++iter < 20);

        var suffixMin = new int[PointCount];
        suffixMin[PointCount - 1] = Math.Min(_ys[PointCount - 1], 100);
        for (var i = PointCount - 2; i >= 0; i--)
            suffixMin[i] = Math.Min(_ys[i], suffixMin[i + 1]);

        var prevY = OriginY;
        for (var i = 0; i < PointCount; i++)
        {
            _ys[i] = Math.Clamp(suffixMin[i], prevY, 100);
            prevY = _ys[i];
        }
    }
}
