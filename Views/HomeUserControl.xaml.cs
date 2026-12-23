using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Net.Http;
using HITAPEX.Controls;
using HITAPEX.Models;
using HITAPEX.Models.Usb;
using HITAPEX.Services;
using HITAPEX.Services.Data;
using HITAPEX.Services.Data.Api;
using HITAPEX.Services.Usb;
using SharpVectors.Converters;

namespace HITAPEX.Views;

/// <summary>
/// 首页仪表盘用户控件，包含以下核心模块：
/// 1. 顶部 Banner 轮播图 —— 支持自动/手动切换，带指示器圆点导航
/// 2. 游戏快速启动列表 —— 支持置顶（FLIP 动画）、滚动条拖拽、鼠标悬浮位移效果
/// 3. 力反馈弧形仪表 —— 模拟方向盘力度反馈数值的圆弧形仪表盘
/// 4. 温度仪表 —— 15 段色块组成的温度指示器，颜色随温度梯度变化
/// 5. 方向盘角度显示 —— 34 段圆环形排列的刻度段，模拟方向盘旋转角度
/// 6. 踏板位置显示 —— 离合器/刹车/油门三通道柱状高度比例显示
/// </summary>
public partial class HomeUserControl : UserControl
{
    // ═══════════════════════════════════════════════════════════════
    // 常量定义
    // ═══════════════════════════════════════════════════════════════

    // —— Banner 轮播常量 ——
    private const int SlideCount = 3;
    private const int AutoPlayInterval = 5000;
    private const double AnimationDuration = 0.5;

    private List<BannerItem>? _banners;
    private Image[]? _slideImages;

    // —— 力反馈弧形仪表（Force Feedback Gauge）常量 ——
    // 圆心坐标 (71.5, 71.5)，半径 60，起始角度 135°（左下），覆盖 270° 弧长
    // 角度计算：以圆心为中心，Math.Cos(rad) 获取 X 偏移，Math.Sin(rad) 获取 Y 偏移
    // WPF 坐标系 Y 轴向下，因此正弦正值向下
    private const double GaugeCenterX = 71.5;
    private const double GaugeCenterY = 71.5;
    private const double GaugeRadius = 60;
    private const double GaugeStartAngle = 135;
    private const double GaugeTotalAngle = 270;

    // —— 温度仪表常量 ——
    // 15 个色块，每块代表 6°C（总刻度 90°C），实际模拟范围 0~120°C
    private const int TemperatureBlockCount = 15;
    private const double TemperaturePerBlock = 6.0;
    private const double MaxTemperature = 90.0;
    
    // ═══════════════════════════════════════════════════════════════
    // 字段 — Banner 轮播
    // ═══════════════════════════════════════════════════════════════
    private int _currentSlide = 0;
    private bool _isInitialized;
    private DispatcherTimer? _autoPlayTimer;
    private Border[]? _indicators;
    private Border[]? _slides;
    private bool _isAnimating = false;

    // ═══════════════════════════════════════════════════════════════
    // 字段 — 游戏列表
    // ═══════════════════════════════════════════════════════════════
    // _isPinning 防抖锁，避免置顶动画期间触发二次点击
    private ObservableCollection<GameItem>? _gameList;
    private bool _isPinning = false;
    private GameDataService? _gameDataService;
    private CancellationTokenSource? _loadGamesCts;
    private bool _isLoadingGames;

    // ═══════════════════════════════════════════════════════════════
    // 字段 — 力反馈仪表
    // ═══════════════════════════════════════════════════════════════
    private double _forceFeedbackValue = 75;

    // ═══════════════════════════════════════════════════════════════
    // 字段 — 温度仪表
    // ═══════════════════════════════════════════════════════════════
    private Path[]? _temperatureBlocks;
    private double _temperatureValue = 0;
    
    // —— 方向盘常量 ——
    // 34 段刻度围绕圆心排列（360°/34 ≈ 10.59° 间隔），模拟 ±900° 转向范围
    // 左右（3/9 点）两段使用粗刻度（27.52 宽）；下半圈亮红、上半圈暗红构成默认姿态
    private const int SteeringWheelSegmentCount = 34;
    private const double SteeringWheelRadius = 60;
    private const double SteeringWheelSegmentWidth = 16.51;
    private const double SteeringWheelSegmentHeight = 5.5;
    private const double MaxSteeringAngle = 900;

    // —— 踏板常量 ——
    // 踏板总高度 135px，顶/底边距确保填充区域始终可见
    private const double PedalHeight = 135;
    private const double PedalTopMargin = 4;
    private const double PedalBottomMargin = 5;

    // ═══════════════════════════════════════════════════════════════
    // 字段 — 方向盘
    // ═══════════════════════════════════════════════════════════════
    private Rectangle[]? _steeringWheelSegments;
    private double _steeringAngle = 0;

    // ═══════════════════════════════════════════════════════════════
    // 字段 — 踏板显示
    // ═══════════════════════════════════════════════════════════════
    private double _clutchValue = 0;
    private double _brakeValue = 0;
    private double _throttleValue = 0;

    // ═══════════════════════════════════════════════════════════════
    // 字段 — 首页设备预览实时数据
    // ═══════════════════════════════════════════════════════════════

    /// <summary>预览数据来源</summary>
    private enum PreviewDataSource { None, Base, Direct }

    /// <summary>未识别基座型号时使用的默认满量程扭矩（Nm），与基座参数页保持一致</summary>
    private const double DefaultMaxTorqueFullScaleNm = 10;

    /// <summary>最近一次收到的基座设备信息（0x8101 回复或设备周期主动上报）</summary>
    private DeviceInfoResponse? _latestBaseInfo;
    /// <summary>最近一次基座设备信息对应的串口设备 Key，用于校验是否仍为当前基座</summary>
    private string? _latestBaseInfoDeviceKey;
    /// <summary>当前基座满量程扭矩（Nm）</summary>
    private double _baseMaxTorqueFullScaleNm = DefaultMaxTorqueFullScaleNm;
    /// <summary>当前基座最大转向角（度），用于换算实时转向角</summary>
    private int _baseMaxSteeringAngle = 900;
    /// <summary>基座预览刷新防重入与合并标记</summary>
    private bool _isRefreshingBasePreview;
    private bool _basePreviewRefreshPending;

    // 预览数据来源标记（后台 HID 线程读取，使用 volatile 保证可见性）
    private volatile bool _wheelViaBase;
    private volatile bool _wheelDirectConnected;
    private volatile bool _pedalViaBase;
    private volatile bool _pedalDirectConnected;
    private volatile int _basePreviewVid;
    private volatile int _basePreviewPid;
    private volatile int _wheelPreviewVid;
    private volatile int _wheelPreviewPid;
    private volatile int _pedalPreviewVid;
    private volatile int _pedalPreviewPid;
    private PreviewDataSource _lastWheelPreviewSource = PreviewDataSource.None;
    private PreviewDataSource _lastPedalPreviewSource = PreviewDataSource.None;

    // 最新 HID 数据（后台线程写入，UI 线程读取）
    private readonly object _hidStateLock = new();
    private bool _hasSteeringRaw;
    private ushort _steeringRaw;
    private ulong _pendingButtonMask;
    private double _latestClutchPercent;
    private double _latestBrakePercent;
    private double _latestThrottlePercent;
    private int _pendingHidUiUpdate;

    /// <summary>面盘物理按键名称（B1~B19），对应按键位 bit0~bit18</summary>
    private static readonly string[] _wheelButtonNames =
        ["B1", "B2", "B3", "B4", "B5", "B6", "B7", "B8", "B9", "B10",
         "B11", "B12", "B13", "B14", "B15", "B16", "B17", "B18", "B19"];

    // ═══════════════════════════════════════════════════════════════
    // 构造函数 & 初始化入口
    // ═══════════════════════════════════════════════════════════════

    public HomeUserControl()
    {
        InitializeComponent();
    }

    /// <summary>
    /// 页面加载入口，初始化所有子模块：
    /// Banner 轮播、力反馈仪表、温度仪表、方向盘、踏板显示、游戏列表
    /// 使用 _isInitialized 标志确保只初始化一次
    /// </summary>
    private void HomeUserControl_Loaded(object sender, RoutedEventArgs e)
    {
        if (_isInitialized) return;
        _isInitialized = true;

        _indicators = new[] { Indicator0, Indicator1, Indicator2 };
        _slides = new[] { Slide0, Slide1, Slide2 };
        _slideImages = new[] { SlideImage0, SlideImage1, SlideImage2 };
        UpdateSlideWidths();
        InitializeSlidePositions();
        StartAutoPlay();

        InitializeForceFeedbackGauge();
        UpdateBaseMaxTorqueDisplay(0);

        InitializeTemperatureGauge();

        InitializeSteeringWheel();

        InitializeGameList();
        _ = LoadBannersAsync();

        // 设备卡片：订阅连接/断开事件、HID 数据与设备信息上报，并初始化连接状态显示
        InitializeDevicePreviewDataSources();
        InitDeviceCardStates();
        _ = RefreshBasePreviewAsync();
    }

    // ═══════════════════════════════════════════════════════════════
    // 首页设备卡片 — 已连接/未连接显示
    // 基座/方向盘/踏板三张卡片随设备连接状态切换；连接时显示标题中的设备名称。
    // ────────────────────────────────────────────────────────────────
    // 采用从右列标签锚点向上查找卡片容器的方式，避免重复编辑窗口根结构；
    // 每个卡片顶层的"未连接"覆盖层在代码中构建并挂到卡片根部。
    // ═══════════════════════════════════════════════════════════════

    private FrameworkElement? _baseNoDeviceOverlay;
    private FrameworkElement? _wheelNoDeviceOverlay;
    private FrameworkElement? _pedalNoDeviceOverlay;
    private FrameworkElement? _shifterNoDeviceOverlay;

    /// <summary>
    /// 订阅 HID 数据、设备信息上报与页面可见性变化，作为首页设备预览的数据源。
    /// 在首次 Loaded 时调用一次。
    /// </summary>
    private void InitializeDevicePreviewDataSources()
    {
        if (App.HidService != null)
        {
            App.HidService.BaseDataReceived += OnBaseHidDataReceived;
            App.HidService.WheelDataReceived += OnWheelHidDataReceived;
            App.HidService.PedalDataReceived += OnPedalHidDataReceived;
        }

        if (App.ProtocolService != null)
            App.ProtocolService.DeviceInfoReceived += OnDeviceInfoReceived;

        // 每次切回首页时刷新基座参数（最大扭矩、最大转向角可能在设备页被修改）
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible) return;
            RefreshDeviceCards();
            _ = RefreshBasePreviewAsync();
        };
    }

    /// <summary>
    /// 订阅设备连接/断开事件，并初始化三张设备卡片的连接状态。
    /// 视图缓存复用，只需订阅一次。
    /// </summary>
    private void InitDeviceCardStates()
    {
        if (App.UsbManager != null)
        {
            App.UsbManager.DeviceConnected += OnDeviceCardConnectionChanged;
            App.UsbManager.DeviceDisconnected += OnDeviceCardConnectionChanged;
        }

        // 每张卡片各建一个独立"未连接"覆盖层（WPF 元素实例只能有一个父级）
        _baseNoDeviceOverlay = BuildNoDeviceOverlay();
        _wheelNoDeviceOverlay = BuildNoDeviceOverlay();
        _pedalNoDeviceOverlay = BuildNoDeviceOverlay();
        _shifterNoDeviceOverlay = BuildNoDeviceOverlay();

        AttachOverlayToCard(BaseStationEnText, _baseNoDeviceOverlay);
        AttachOverlayToCard(WheelEnText, _wheelNoDeviceOverlay);
        AttachOverlayToCard(PedalsEnText, _pedalNoDeviceOverlay);
        AttachOverlayToCard(ShifterText, _shifterNoDeviceOverlay);

        RefreshDeviceCards();
    }

    /// <summary>设备连接/断开事件：封送到 UI 线程后刷新设备卡片状态</summary>
    private void OnDeviceCardConnectionChanged(UsbDeviceInfo device)
    {
        if (Dispatcher.CheckAccess())
            HandleDeviceCardConnectionChanged(device);
        else
            Dispatcher.BeginInvoke(() => HandleDeviceCardConnectionChanged(device));
    }

    /// <summary>处理设备连接/断开：基座插拔时清理或刷新基座实时数据与转发设备状态</summary>
    private void HandleDeviceCardConnectionChanged(UsbDeviceInfo device)
    {
        var descriptor = DeviceRegistry.FindByVidPid(device.Vid, device.Pid);
        if (descriptor?.DeviceType == DeviceType.Base)
        {
            if (FindConnectedNormalDevice(DeviceType.Base, App.UsbManager?.ConnectedDevices) == null)
            {
                // 基座断开：清理基座实时数据与缓存的设备信息
                _latestBaseInfo = null;
                _latestBaseInfoDeviceKey = null;
                _baseMaxSteeringAngle = (int)MaxSteeringAngle;
                UpdateTemperatureDisplay(0);
                UpdateBaseMaxTorqueDisplay(0);
            }
            else
            {
                _ = RefreshBasePreviewAsync();
            }
        }
        RefreshDeviceCards();
    }

    /// <summary>把"未连接"覆盖层挂到指定卡片的根部（附加在最后 → 显示在最上层）</summary>
    private static void AttachOverlayToCard(TextBlock anchor, FrameworkElement overlay)
    {
        var (cardRoot, _) = FindDeviceCardGrids(anchor);
        if (cardRoot != null)
            cardRoot.Children.Add(overlay);
    }

    /// <summary>
    /// 刷新三张设备卡片的连接状态与设备名称，并更新预览数据来源。
    /// 面盘/踏板通过基座连接时，数据由基座 HID 转发；若同时存在直连设备，优先使用基座转发。
    /// </summary>
    private void RefreshDeviceCards()
    {
        if (BaseStationEnText == null) return;

        var connectedDevices = App.UsbManager?.ConnectedDevices;
        var baseDevice = FindConnectedNormalDevice(DeviceType.Base, connectedDevices);
        var wheelDirectDevice = FindConnectedNormalDevice(DeviceType.Wheel, connectedDevices);
        var pedalDirectDevice = FindConnectedNormalDevice(DeviceType.Pedal, connectedDevices);

        if (baseDevice == null)
        {
            _latestBaseInfo = null;
            _latestBaseInfoDeviceKey = null;
            _basePreviewVid = 0;
            _basePreviewPid = 0;
            _baseMaxTorqueFullScaleNm = DefaultMaxTorqueFullScaleNm;
        }
        else
        {
            _basePreviewVid = baseDevice.Vid;
            _basePreviewPid = baseDevice.Pid;
            var baseDescriptor = DeviceRegistry.FindByVidPid(baseDevice.Vid, baseDevice.Pid);
            var fullScale = baseDescriptor?.MaxTorqueNm ?? 0;
            _baseMaxTorqueFullScaleNm = fullScale > 0 ? fullScale : DefaultMaxTorqueFullScaleNm;
        }

        // 只有缓存信息属于当前已连接基座时才视为有效
        bool baseInfoValid = baseDevice != null && _latestBaseInfo != null &&
            string.Equals(_latestBaseInfoDeviceKey, baseDevice.DeviceKey, StringComparison.OrdinalIgnoreCase);

        // 临时调试模拟：基座 HID 模拟运行时，即使基座未连接面盘/踏板，也按"通过基座连接"展示实时 HID 数据
        bool simulationRunning = baseDevice != null &&
            App.HidService?.IsBaseSimulationRunningForTest == true;
        bool wheelSimulatedConnected = simulationRunning;
        bool pedalSimulatedConnected = simulationRunning;

        _wheelViaBase = wheelSimulatedConnected || (baseInfoValid && _latestBaseInfo!.IsWheelConnected);
        _pedalViaBase = pedalSimulatedConnected || (baseInfoValid && _latestBaseInfo!.IsPedalConnected);
        _wheelDirectConnected = wheelDirectDevice != null;
        _pedalDirectConnected = pedalDirectDevice != null;

        bool wheelConnected = _wheelViaBase || _wheelDirectConnected;
        bool pedalConnected = _pedalViaBase || _pedalDirectConnected;

        string baseName = GetDeviceModelName(baseDevice);
        string wheelName;
        if (_wheelViaBase)
        {
            _wheelPreviewVid = baseDevice!.Vid;
            _wheelPreviewPid = baseDevice.Pid;
            if (wheelSimulatedConnected)
                wheelName = DeviceRegistry.Devices.FirstOrDefault(d => d.DeviceType == DeviceType.Wheel)?.ModelName ?? "A1面盘";
            else
                wheelName = GetWheelModelFromConnectionStatus(_latestBaseInfo!.WheelConnectionStatus);
        }
        else if (wheelDirectDevice != null)
        {
            _wheelPreviewVid = wheelDirectDevice.Vid;
            _wheelPreviewPid = wheelDirectDevice.Pid;
            wheelName = GetDeviceModelName(wheelDirectDevice);
        }
        else
        {
            _wheelPreviewVid = 0;
            _wheelPreviewPid = 0;
            wheelName = string.Empty;
        }

        string pedalName;
        if (_pedalViaBase)
        {
            _pedalPreviewVid = baseDevice!.Vid;
            _pedalPreviewPid = baseDevice.Pid;
            if (pedalSimulatedConnected)
                pedalName = DeviceRegistry.Devices.FirstOrDefault(d => d.DeviceType == DeviceType.Pedal)?.ModelName ?? "A1踏板";
            else
                pedalName = GetPedalModelFromConnectionStatus(_latestBaseInfo!.PedalConnectionStatus);
        }
        else if (pedalDirectDevice != null)
        {
            _pedalPreviewVid = pedalDirectDevice.Vid;
            _pedalPreviewPid = pedalDirectDevice.Pid;
            pedalName = GetDeviceModelName(pedalDirectDevice);
        }
        else
        {
            _pedalPreviewVid = 0;
            _pedalPreviewPid = 0;
            pedalName = string.Empty;
        }

        // 数据来源变化时清理上一来源的实时状态
        var wheelSource = _wheelViaBase ? PreviewDataSource.Base
            : (_wheelDirectConnected ? PreviewDataSource.Direct : PreviewDataSource.None);
        if (wheelSource != _lastWheelPreviewSource)
        {
            lock (_hidStateLock)
            {
                _pendingButtonMask = 0;
                _hasSteeringRaw = false;
                _steeringRaw = 0;
            }
            _lastWheelPreviewSource = wheelSource;
        }

        var pedalSource = _pedalViaBase ? PreviewDataSource.Base
            : (_pedalDirectConnected ? PreviewDataSource.Direct : PreviewDataSource.None);
        if (pedalSource != _lastPedalPreviewSource)
        {
            lock (_hidStateLock)
            {
                _latestClutchPercent = 0;
                _latestBrakePercent = 0;
                _latestThrottlePercent = 0;
            }
            _lastPedalPreviewSource = pedalSource;
        }

        ApplyDeviceCardState(BaseStationEnText, BaseStationEnText, _baseNoDeviceOverlay, BaseGroupIcon, baseDevice != null, baseName);
        ApplyDeviceCardState(WheelEnText, WheelEnText, _wheelNoDeviceOverlay, WheelGroupIcon, wheelConnected, wheelName);
        ApplyDeviceCardState(PedalsEnText, PedalsEnText, _pedalNoDeviceOverlay, PedalGroupIcon, pedalConnected, pedalName);
        // 第四张（手刹）与前三张显示方式一致，但当前无该设备 → 恒为未连接
        ApplyDeviceCardState(ShifterText, null, _shifterNoDeviceOverlay, null, false, string.Empty);

        UpdateWheelPreviewState(_wheelViaBase, _wheelDirectConnected);
        if (!pedalConnected)
            UpdatePedalDisplay(0, 0, 0);
    }

    /// <summary>
    /// 根据连接状态设置单张设备卡片，四张卡片统一走此逻辑。
    /// <paramref name="gridAnchor"/> 用于向上定位卡片容器；<paramref name="subtitle"/> 为标题下方的英文/设备名称行（可能为空）。
    /// 连接：显示标题+实时数据+设备名+跳转图标；未连接：仅保留标题并居中显示"未连接"覆盖层。
    /// </summary>
    private void ApplyDeviceCardState(FrameworkElement gridAnchor, FrameworkElement? subtitle,
        FrameworkElement? overlay, FrameworkElement? groupIcon, bool connected, string? deviceName)
    {
        var (cardRoot, contentGrid) = FindDeviceCardGrids(gridAnchor);
        if (cardRoot == null || contentGrid == null) return;

        if (connected)
        {
            // 已连接：显示第一行标题、英文设备名、跳转图标与全部实时内容，隐藏"未连接"覆盖层
            contentGrid.Visibility = Visibility.Visible;
            for (int i = 0; i < contentGrid.Children.Count; i++)
                contentGrid.Children[i].Visibility = Visibility.Visible;

            if (subtitle != null)
                subtitle.Visibility = Visibility.Visible;
            if (groupIcon != null)
                groupIcon.Visibility = Visibility.Visible;
            if (overlay != null)
                overlay.Visibility = Visibility.Collapsed;

            // 英文副标题行显示连接到的设备名称
            if (subtitle != null && !string.IsNullOrEmpty(deviceName))
                subtitle.SetValue(TextBlock.TextProperty, deviceName);
        }
        else
        {
            // 未连接：保留第一行设备类型标题，隐藏英文设备名与跳转图标，
            // 隐藏其余实时内容，下方居中显示带棋盘渐变的"未连接"覆盖层
            contentGrid.Visibility = Visibility.Visible;
            if (contentGrid.Children.Count > 1)
            {
                for (int i = 1; i < contentGrid.Children.Count; i++)
                    contentGrid.Children[i].Visibility = Visibility.Collapsed;
            }

            if (subtitle != null)
                subtitle.Visibility = Visibility.Collapsed;
            if (groupIcon != null)
                groupIcon.Visibility = Visibility.Collapsed;
            if (overlay != null)
                overlay.Visibility = Visibility.Visible;
        }
    }

    /// <summary>
    /// 从卡片内某个已命名元素向上查找其所属的设备卡片容器。
    /// 返回 (卡片根 Grid, 卡片内容 Grid)。
    /// 卡片根 Grid 的特征是显式宽度 289（当前首页设备卡片的统一宽度）。
    /// </summary>
    private static (Grid? cardRoot, Grid? contentGrid) FindDeviceCardGrids(FrameworkElement anchor)
    {
        FrameworkElement? node = anchor;
        while (node?.Parent is FrameworkElement parent)
        {
            if (parent is Grid grid && Math.Abs(grid.Width - 289) < 1)
                return (grid, node as Grid);
            node = parent;
        }
        return (null, null);
    }

    /// <summary>查找指定设备类型的第一台已连接正常模式设备</summary>
    private static UsbDeviceInfo? FindConnectedNormalDevice(DeviceType type, IEnumerable<UsbDeviceInfo>? devices)
    {
        if (devices == null) return null;

        return devices.FirstOrDefault(d =>
        {
            var descriptor = DeviceRegistry.FindByVidPid(d.Vid, d.Pid);
            return descriptor != null && descriptor.DeviceType == type
                   && descriptor.IsNormalMode(d.Vid, d.Pid);
        });
    }

    /// <summary>获取设备显示名称</summary>
    private static string GetDeviceModelName(UsbDeviceInfo? device)
    {
        if (device == null) return string.Empty;
        var descriptor = DeviceRegistry.FindByVidPid(device.Vid, device.Pid);
        return descriptor?.ModelName ?? device.Name;
    }

    /// <summary>根据基座上报的面盘连接状态字节，返回面盘型号名称</summary>
    private static string GetWheelModelFromConnectionStatus(int status)
    {
        return status switch
        {
            0x01 => "S1面盘",
            0x02 => "S2面盘",
            0x03 => "S3面盘",
            0x04 => "S4面盘",
            _ => LocalizationService.Instance["Status.DeviceTypeWheel"]
        };
    }

    /// <summary>根据基座上报的踏板连接状态字节，返回踏板型号名称</summary>
    private static string GetPedalModelFromConnectionStatus(int status)
    {
        return status switch
        {
            0x01 => "A1踏板",
            0x02 => "A2踏板",
            0x03 => "A3踏板",
            0x04 => "A4踏板",
            _ => LocalizationService.Instance["Status.DeviceTypePedal"]
        };
    }

    // ═══════════════════════════════════════════════════════════════
    // 首页设备预览 — 设备信息（0x8101）与基座参数（0x2101）
    // ═══════════════════════════════════════════════════════════════

    /// <summary>设备信息帧回调（0x8101 回复或设备周期主动上报），可能在后台线程触发</summary>
    private void OnDeviceInfoReceived(UsbDeviceInfo device, DeviceInfoResponse info)
    {
        var descriptor = DeviceRegistry.FindByVidPid(device.Vid, device.Pid);
        if (descriptor == null || descriptor.DeviceType != DeviceType.Base
            || !descriptor.IsNormalMode(device.Vid, device.Pid))
            return;

        if (Dispatcher.CheckAccess())
            ApplyBaseInfo(device, info);
        else
            Dispatcher.BeginInvoke(() => ApplyBaseInfo(device, info));
    }

    /// <summary>应用基座设备信息：刷新基座温度与通过基座连接的面盘/踏板状态</summary>
    private void ApplyBaseInfo(UsbDeviceInfo device, DeviceInfoResponse info)
    {
        var baseDevice = FindConnectedNormalDevice(DeviceType.Base, App.UsbManager?.ConnectedDevices);
        if (baseDevice == null ||
            !string.Equals(baseDevice.DeviceKey, device.DeviceKey, StringComparison.OrdinalIgnoreCase))
            return;

        _latestBaseInfo = info;
        _latestBaseInfoDeviceKey = device.DeviceKey;
        SetTemperature(info.BaseTemperature);
        RefreshDeviceCards();
    }

    /// <summary>刷新基座预览数据：串行请求并合并期间重复触发</summary>
    private async Task RefreshBasePreviewAsync()
    {
        if (_isRefreshingBasePreview)
        {
            _basePreviewRefreshPending = true;
            return;
        }

        _isRefreshingBasePreview = true;
        try
        {
            do
            {
                _basePreviewRefreshPending = false;
                await FetchBasePreviewOnceAsync();
            } while (_basePreviewRefreshPending);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[HomeControl] 刷新基座预览数据异常: {ex.Message}");
        }
        finally
        {
            _isRefreshingBasePreview = false;
        }
    }

    /// <summary>主动获取一次基座设备信息（0x8101）与基座参数（0x2101）</summary>
    private async Task FetchBasePreviewOnceAsync()
    {
        var baseDevice = FindConnectedNormalDevice(DeviceType.Base, App.UsbManager?.ConnectedDevices);
        if (baseDevice == null) return;

        if (App.FirmwareUpdater != null)
        {
            var info = await App.FirmwareUpdater.GetDeviceInfoAsync(baseDevice, DeviceType.Base);
            if (info != null)
                ApplyBaseInfo(baseDevice, info);
        }

        if (App.ProtocolService == null) return;

        var command = DeviceProtocolService.BuildGetBaseParametersCommand();
        var response = await App.ProtocolService.SendCommandAsync(baseDevice.DeviceKey, command);
        var parameters = response != null ? DeviceProtocolService.ParseBaseParametersResponse(response) : null;
        if (parameters == null) return;

        // 请求期间基座可能已断开或被替换，应用前再次确认
        var currentBase = FindConnectedNormalDevice(DeviceType.Base, App.UsbManager?.ConnectedDevices);
        if (currentBase == null ||
            !string.Equals(currentBase.DeviceKey, baseDevice.DeviceKey, StringComparison.OrdinalIgnoreCase))
            return;

        _baseMaxSteeringAngle = parameters.MaxSteeringAngle > 0
            ? parameters.MaxSteeringAngle
            : (int)MaxSteeringAngle;
        UpdateBaseMaxTorqueDisplay(parameters.MaxTorque);
        RefreshDeviceCards();
    }

    // ═══════════════════════════════════════════════════════════════
    // 首页设备预览 — HID 实时数据（基座转发优先，其次直连）
    // ═══════════════════════════════════════════════════════════════

    /// <summary>基座 HID 回调：面盘通过基座连接时提供转向角与按键，踏板通过基座连接时提供三轴数据</summary>
    private void OnBaseHidDataReceived(UsbDeviceInfo device, HidBaseData data)
    {
        if (device.Vid != _basePreviewVid || device.Pid != _basePreviewPid) return;

        bool changed = false;
        lock (_hidStateLock)
        {
            if (_wheelViaBase)
            {
                _steeringRaw = data.Steering;
                _hasSteeringRaw = true;
                _pendingButtonMask = ExtractButtonMask(data.ButtonBits);
                changed = true;
            }

            if (_pedalViaBase)
            {
                _latestClutchPercent = data.Clutch / 65535.0 * 100.0;
                _latestBrakePercent = data.Brake / 65535.0 * 100.0;
                _latestThrottlePercent = data.Throttle / 65535.0 * 100.0;
                changed = true;
            }
        }

        if (changed) ScheduleHidUiUpdate();
    }

    /// <summary>面盘直连 HID 回调：提供按键响应数据</summary>
    private void OnWheelHidDataReceived(UsbDeviceInfo device, HidWheelData data)
    {
        if (_wheelViaBase || !_wheelDirectConnected) return;
        if (device.Vid != _wheelPreviewVid || device.Pid != _wheelPreviewPid) return;

        lock (_hidStateLock)
        {
            _pendingButtonMask = ExtractButtonMask(data.ButtonBits);
        }
        ScheduleHidUiUpdate();
    }

    /// <summary>踏板直连 HID 回调：提供离合/刹车/油门数据</summary>
    private void OnPedalHidDataReceived(UsbDeviceInfo device, HidPedalData data)
    {
        if (_pedalViaBase || !_pedalDirectConnected) return;
        if (device.Vid != _pedalPreviewVid || device.Pid != _pedalPreviewPid) return;

        lock (_hidStateLock)
        {
            _latestClutchPercent = data.ClutchPercent;
            _latestBrakePercent = data.BrakePercent;
            _latestThrottlePercent = data.GasPercent;
        }
        ScheduleHidUiUpdate();
    }

    /// <summary>按键位图转 64 位掩码（bit0=按键1）</summary>
    private static ulong ExtractButtonMask(byte[] bits)
    {
        ulong mask = 0;
        int byteCount = Math.Min(bits.Length, 8);
        for (int i = 0; i < byteCount; i++)
            mask |= (ulong)bits[i] << (i * 8);
        return mask;
    }

    /// <summary>合并高频 HID 更新：同一渲染帧内只排队一次 UI 刷新</summary>
    private void ScheduleHidUiUpdate()
    {
        if (Interlocked.Exchange(ref _pendingHidUiUpdate, 1) == 0)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
            {
                Interlocked.Exchange(ref _pendingHidUiUpdate, 0);
                ApplyHidStateToUi();
            }));
        }
    }

    /// <summary>把最新 HID 数据写入界面</summary>
    private void ApplyHidStateToUi()
    {
        bool wheelViaBase = _wheelViaBase;
        bool wheelDirect = _wheelDirectConnected;
        bool pedalViaBase = _pedalViaBase;
        bool pedalDirect = _pedalDirectConnected;

        bool hasSteering;
        ushort steeringRaw;
        ulong buttonMask;
        double clutch, brake, throttle;

        lock (_hidStateLock)
        {
            hasSteering = _hasSteeringRaw;
            steeringRaw = _steeringRaw;
            buttonMask = _pendingButtonMask;
            clutch = _latestClutchPercent;
            brake = _latestBrakePercent;
            throttle = _latestThrottlePercent;
        }

        if (wheelViaBase || wheelDirect)
        {
            if (wheelViaBase && hasSteering)
                UpdateSteeringWheel(ConvertSteeringRawToAngle(steeringRaw, _baseMaxSteeringAngle));
            UpdateButtonResponseDisplay(buttonMask);
        }

        if (pedalViaBase || pedalDirect)
            UpdatePedalDisplay(clutch, brake, throttle);
    }

    /// <summary>原始转向值（0-65535，0x8000 归中）换算为角度（最大转向角为总行程，左右各半）</summary>
    private static double ConvertSteeringRawToAngle(ushort raw, int maxAngle)
    {
        if (maxAngle <= 0) maxAngle = (int)MaxSteeringAngle;
        var halfAngle = maxAngle / 2.0;
        var normalized = (raw - 32768.0) / 32768.0;
        return Math.Clamp(normalized * halfAngle, -halfAngle, halfAngle);
    }

    /// <summary>刷新面盘预览的转向角显示与圆环姿态</summary>
    private void UpdateWheelPreviewState(bool viaBase, bool directConnected)
    {
        if (SteeringWheelRotate == null || SteeringAngleText == null || MaxSteeringAngleText == null)
            return;

        if (viaBase)
        {
            bool hasSteering;
            ushort steeringRaw;
            ulong buttonMask;
            lock (_hidStateLock)
            {
                hasSteering = _hasSteeringRaw;
                steeringRaw = _steeringRaw;
                buttonMask = _pendingButtonMask;
            }

            MaxSteeringAngleText.Text = $"{_baseMaxSteeringAngle}°";
            UpdateSteeringWheel(hasSteering
                ? ConvertSteeringRawToAngle(steeringRaw, _baseMaxSteeringAngle)
                : 0);
            UpdateButtonResponseDisplay(buttonMask);
        }
        else if (directConnected)
        {
            // 面盘直连 USB 时基座不在链路中，无法获取转向角与最大转向角
            SteeringWheelRotate.Angle = 0;
            SteeringAngleText.Text = "---°";
            MaxSteeringAngleText.Text = "---°";

            ulong buttonMask;
            lock (_hidStateLock)
            {
                buttonMask = _pendingButtonMask;
            }
            UpdateButtonResponseDisplay(buttonMask);
        }
        else
        {
            SteeringWheelRotate.Angle = 0;
            SteeringAngleText.Text = "---°";
            MaxSteeringAngleText.Text = "---°";
            UpdateButtonResponseDisplay(0);
        }
    }

    /// <summary>更新按键响应指示器：显示当前按下的第一个物理按键（B1~B19）</summary>
    private void UpdateButtonResponseDisplay(ulong mask)
    {
        int pressedIndex = -1;
        for (int i = 0; i < _wheelButtonNames.Length; i++)
        {
            if ((mask & (1UL << i)) != 0)
            {
                pressedIndex = i;
                break;
            }
        }

        if (ButtonResponseText != null)
        {
            ButtonResponseText.Text = pressedIndex >= 0
                ? _wheelButtonNames[pressedIndex]
                : LocalizationService.Instance["DeviceParam.UnknownVersion"];
        }

        if (ButtonResponseDot != null)
            ButtonResponseDot.Opacity = pressedIndex >= 0 ? 1.0 : 0.25;
    }

    /// <summary>更新基座卡片的最大扭矩显示（弧形按百分比，文字按 Nm）</summary>
    private void UpdateBaseMaxTorqueDisplay(int maxTorquePercent)
    {
        maxTorquePercent = Math.Clamp(maxTorquePercent, 0, 100);
        _forceFeedbackValue = maxTorquePercent;
        UpdateForceFeedbackArc(maxTorquePercent);

        if (ForceFeedbackText != null)
            ForceFeedbackText.Text = (maxTorquePercent / 100.0 * _baseMaxTorqueFullScaleNm).ToString("0.#");
    }

    /// <summary>构建"未连接"覆盖层：与第四张卡片一致——棋盘渐变背景框 + 断开图标 + 居中文字</summary>
    private static FrameworkElement BuildNoDeviceOverlay()
    {
        var box = new Grid
        {
            Width = 143.75,
            Height = 127.78,
            HorizontalAlignment = HorizontalAlignment.Center,
            // 与第四张卡片一致：内容框置于标题下方固定偏移（内容区顶部 12 + 标题行高 ~25 + 40 间隔）
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 78, 0, 0),
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed
        };

        // 棋盘格背景（#EEEEEE 双格平铺，20% 不透明度 + 上下渐隐）
        var checker = new Rectangle { Opacity = 0.2 };
        var checkerBrush = new DrawingBrush
        {
            Viewport = new Rect(0, 0, 31.944, 31.944),
            ViewportUnits = BrushMappingMode.Absolute,
            TileMode = TileMode.Tile
        };
        var geometryGroup = new GeometryGroup();
        geometryGroup.Children.Add(new RectangleGeometry(new Rect(0, 0, 15.972, 15.972)));
        geometryGroup.Children.Add(new RectangleGeometry(new Rect(15.972, 15.972, 15.972, 15.972)));
        checkerBrush.Drawing = new GeometryDrawing
        {
            Brush = new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE)),
            Geometry = geometryGroup
        };
        checker.Fill = checkerBrush;

        var maskGradient = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(0, 1)
        };
        maskGradient.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x00, 0x00, 0x00), 0));
        maskGradient.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0x00, 0x00, 0x00), 0.38));
        maskGradient.GradientStops.Add(new GradientStop(Color.FromArgb(0x1A, 0x00, 0x00, 0x00), 1));
        checker.OpacityMask = maskGradient;
        box.Children.Add(checker);

        // 断开图标 + 居中文字
        var icon = new SvgViewbox
        {
            Source = new Uri("/Assets/disconnect.svg", UriKind.Relative),
            Width = 27,
            Height = 27,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 8)
        };

        var text = new TextBlock
        {
            Width = 120,
            FontSize = 16,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE)),
            HorizontalAlignment = HorizontalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        // 使用绑定以支持语言切换自动刷新
        text.SetBinding(TextBlock.TextProperty, new Binding
        {
            Source = LocalizationService.Instance,
            Path = new PropertyPath("[Home.DeviceNotConnected]")
        });

        var stack = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            // 与第四张卡片一致：图标+文字在内容框顶部向下偏移 30
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 30, 0, 0)
        };
        stack.Children.Add(icon);
        stack.Children.Add(text);
        box.Children.Add(stack);

        return box;
    }

    // ═══════════════════════════════════════════════════════════════
    // 游戏列表 — 数据加载与初始化
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// 初始化游戏列表数据源，注册 GameDataService 状态变更监听，
    /// 异步加载游戏数据，并在布局完成后更新滚动条尺寸
    /// </summary>
    private async void InitializeGameList()
    {
        _gameDataService = App.GameDataService;
        _gameDataService!.StateChanged += OnGameDataStateChanged;

        _gameList = new ObservableCollection<GameItem>();
        GameListItemsControl.ItemsSource = _gameList;

        ShowGameLoadingState();
        await LoadGamesAsync();

        Dispatcher.BeginInvoke(() => UpdateScrollbarThumb(), DispatcherPriority.Loaded);
    }

    /// <summary>
    /// 异步加载游戏列表，按置顶状态、安装状态、最近启动时间排序
    /// 网络失败时回退到本地缓存数据
    /// </summary>
    private async Task LoadGamesAsync(bool forceRefresh = false)
    {
        if (_gameDataService == null || _isLoadingGames) return;
        _isLoadingGames = true;

        _loadGamesCts?.Cancel();
        _loadGamesCts = new CancellationTokenSource();

        try
        {
            var games = await _gameDataService.GetGamesAsync(forceRefresh, _loadGamesCts.Token);
            _gameDataService.EnrichWithInstallStatus(games);

            var sorted = games
                .OrderByDescending(g => g.IsPinned)
                .ThenByDescending(g => g.IsInstalled)
                .ThenByDescending(g => g.LastLaunchTime ?? DateTime.MinValue)
                .ThenBy(g => g.Name);

            _gameList?.Clear();
            foreach (var game in sorted)
            {
                _gameList?.Add(game);
            }

            HideGameLoadingState();
        }
        catch (GameServiceException ex) when (ex.IsClientError)
        {
            HideGameLoadingState();
        }
        catch (Exception)
        {
            HideGameLoadingState();
            var cached = _gameDataService.GetCachedGames();
            if (cached != null && cached.Count > 0)
            {
                var sorted = cached
                    .OrderByDescending(g => g.IsPinned)
                    .ThenByDescending(g => g.IsInstalled)
                    .ThenByDescending(g => g.LastLaunchTime ?? DateTime.MinValue)
                    .ThenBy(g => g.Name);

                _gameList?.Clear();
                foreach (var game in sorted)
                    _gameList?.Add(game);
            }
        }
        finally
        {
            _isLoadingGames = false;
        }
    }

    private async void OnGameDataStateChanged(GameDataState state)
    {
        if (state != GameDataState.Loaded)
            return;

        // 应用退出时 Dispatcher 会取消尚未执行的派发操作，此时直接跳过，
        // 避免 async void 中抛出未被捕获的 TaskCanceledException。
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.HasShutdownStarted)
            return;

        try
        {
            // InvokeAsync 返回的内部 Task 需要显式 await，否则加载逻辑中的异常会被静默丢弃
            var loadTask = await dispatcher.InvokeAsync(() => LoadGamesAsync());
            await loadTask;
        }
        catch (OperationCanceledException)
        {
            // Dispatcher 关闭导致派发被取消，退出阶段无需处理
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[HomeControl] 刷新游戏列表异常: {ex}");
        }
    }

    private void ShowGameLoadingState()
    {
        if (GameLoadingOverlay != null)
            GameLoadingOverlay.Visibility = Visibility.Visible;
    }

    private void HideGameLoadingState()
    {
        if (GameLoadingOverlay != null)
            GameLoadingOverlay.Visibility = Visibility.Collapsed;
    }

    // ═══════════════════════════════════════════════════════════════
    // 游戏列表 — 置顶动画（FLIP 模式）
    // ═══════════════════════════════════════════════════════════════
    // 采用 FLIP（First-Last-Invert-Play）动画模式：
    //   1. First  — 记录移动前所有受影响元素的绝对 X 坐标
    //   2. Last   — 瞬间执行 ObservableCollection.Move 并强制 WPF 重排
    //   3. Invert — 计算位移差值 deltaX，设置 RenderTransform 为逆向偏移
    //   4. Play   — 播放从 deltaX→0 的补间动画，实现平滑过渡
    // 防抖保护：_isPinning 标志防止动画期间二次触发
    // 关键修复：动画 From 显式指定 deltaX，避免属性锁定；
    //           Completed 中调用 BeginAnimation(null) 彻底解锁 TranslateTransform.X

    private void PinButton_Click(object sender, MouseButtonEventArgs e)
    {
        if (_isPinning || _gameList == null) return;
        
        if (sender is FrameworkElement element && element.DataContext is GameItem gameItem)
        {
            e.Handled = true;
            _isPinning = true;
            
            var currentIndex = _gameList.IndexOf(gameItem);
            
            if (gameItem.IsPinned)
            {
                gameItem.IsPinned = false;
                _gameDataService?.SaveUserData(gameItem);
                var pinnedCount = _gameList.Count(g => g.IsPinned);
                var newIndex = pinnedCount;
                if (currentIndex != newIndex)
                {
                    AnimateMoveToPosition(currentIndex, newIndex);
                }
                else
                {
                    _isPinning = false;
                }
            }
            else
            {
                var currentPinned = _gameList.FirstOrDefault(g => g.IsPinned);
                if (currentPinned != null && currentPinned != gameItem)
                {
                    currentPinned.IsPinned = false;
                    _gameDataService?.SaveUserData(currentPinned);
                }

                gameItem.IsPinned = true;
                _gameDataService?.SaveUserData(gameItem);
                
                if (currentIndex != 0)
                {
                    AnimateMoveToPosition(currentIndex, 0);
                }
                else
                {
                    _isPinning = false;
                }
            }
        }
    }

    /// <summary>
    /// 执行 FLIP 动画：在 ObservableCollection.Move 前后记录坐标，计算差值后播放位移动画
    /// 通过 RenderTransform 的 TranslateTransform 实现平滑过渡，完成后解锁动画属性
    /// </summary>
    private void AnimateMoveToPosition(int fromIndex, int toIndex)
    {
        if (_gameList == null || fromIndex == toIndex)
        {
            _isPinning = false;
            return;
        }

        // 1. 【First】记录记录移动前所有图标的绝对全局 X 坐标
        var positionMap = new Dictionary<int, double>();
        int minIndex = Math.Min(fromIndex, toIndex);
        int maxIndex = Math.Max(fromIndex, toIndex);

        for (int i = minIndex; i <= maxIndex; i++)
        {
            var container = GameListItemsControl.ItemContainerGenerator.ContainerFromIndex(i) as FrameworkElement;
            if (container != null)
            {
                var pos = container.TransformToAncestor(GameListItemsControl).Transform(new Point(0, 0));
                positionMap[i] = pos.X;
            }
        }

        // 2. 【Last】瞬间执行数据移动并强制 WPF 重新排版
        var movingItem = _gameList[fromIndex];
        _gameList.Move(fromIndex, toIndex);
        GameListItemsControl.UpdateLayout();

        var storyboard = new Storyboard();
        var duration = new Duration(TimeSpan.FromMilliseconds(450));
        var easing = new CubicEase { EasingMode = EasingMode.EaseInOut };

        // 3. 【Invert & Play】计算差值并播放补间动画
        for (int i = minIndex; i <= maxIndex; i++)
        {
            var container = GameListItemsControl.ItemContainerGenerator.ContainerFromItem(_gameList[i]) as FrameworkElement;

            if (container != null && positionMap.TryGetValue(getIndexInMap(i, fromIndex, toIndex), out double oldX))
            {
                var newPos = container.TransformToAncestor(GameListItemsControl).Transform(new Point(0, 0));
                double deltaX = oldX - newPos.X;

                if (container.RenderTransform is not TranslateTransform)
                {
                    container.RenderTransform = new TranslateTransform();
                }

                Panel.SetZIndex(container, (_gameList[i] == movingItem) ? 999 : 0);

                // 【关键修复 1】：显式指定 From，无视任何之前的属性锁死，强制从 deltaX 开始动画！
                var anim = new DoubleAnimation
                {
                    From = deltaX,
                    To = 0,
                    Duration = duration,
                    EasingFunction = easing
                };

                Storyboard.SetTarget(anim, container);
                Storyboard.SetTargetProperty(anim, new PropertyPath("(UIElement.RenderTransform).(TranslateTransform.X)"));
                storyboard.Children.Add(anim);
            }
        }

        // 辅助闭包：映射移动前的数据索引
        int getIndexInMap(int currentIndex, int fIdx, int tIdx)
        {
            if (currentIndex == tIdx) return fIdx;
            if (fIdx > tIdx) return currentIndex - 1;
            return currentIndex + 1;
        }

        // 4. 清理现场
        storyboard.Completed += (s, e) => {
            _isPinning = false;

            foreach (var item in _gameList)
            {
                var c = GameListItemsControl.ItemContainerGenerator.ContainerFromItem(item) as FrameworkElement;
                if (c != null)
                {
                    Panel.SetZIndex(c, 0);

                    // 【关键修复 2】：动画结束后，传入 null 彻底解除对 X 属性的动画锁定
                    if (c.RenderTransform is TranslateTransform t)
                    {
                        t.BeginAnimation(TranslateTransform.XProperty, null);
                        t.X = 0; // 解锁后，将属性安全地归零
                    }
                }
            }
        };

        storyboard.Begin();
    }

    // ═══════════════════════════════════════════════════════════════
    // 游戏列表 — 自定义滚动条
    // ═══════════════════════════════════════════════════════════════
    // 游戏列表使用水平 ScrollViewer，底部配有自定义拖拽滚动条
    // 滚动条 thumb 尺寸按 viewport/extent 比例缩放，通过 TranslateTransform 定位

    /// <summary>
    /// 鼠标滚轮滚动事件：将滚轮 delta 映射为水平滚动偏移
    /// </summary>
    private void GameScrollViewer_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is ScrollViewer scrollViewer)
        {
            e.Handled = true;
            scrollViewer.ScrollToHorizontalOffset(scrollViewer.HorizontalOffset - e.Delta / 3);
        }
    }

    private void GameScrollViewer_ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        UpdateScrollbarThumb();
    }

    /// <summary>
    /// 根据 ScrollViewer 的视口/内容比例更新自定义滚动条 thumb 的宽度和 X 偏移位置
    /// </summary>
    private void UpdateScrollbarThumb()
    {
        if (GameScrollViewer == null || ScrollbarThumb == null || ScrollbarTrack == null) return;
        
        var viewportWidth = GameScrollViewer.ViewportWidth;
        var extentWidth = GameScrollViewer.ExtentWidth;
        var horizontalOffset = GameScrollViewer.HorizontalOffset;
        
        if (extentWidth <= viewportWidth)
        {
            ScrollbarThumb.Width = ScrollbarTrack.ActualWidth;
            ResetThumbPosition();
            return;
        }
        
        var thumbWidth = Math.Max(10, (viewportWidth / extentWidth) * ScrollbarTrack.ActualWidth);
        ScrollbarThumb.Width = thumbWidth;
        
        var maxOffset = extentWidth - viewportWidth;
        var thumbPosition = (horizontalOffset / maxOffset) * (ScrollbarTrack.ActualWidth - thumbWidth);
        
        if (ScrollbarThumb.RenderTransform is TransformGroup transformGroup)
        {
            foreach (var transform in transformGroup.Children)
            {
                if (transform is TranslateTransform translateTransform)
                {
                    translateTransform.X = thumbPosition;
                    break;
                }
            }
        }
    }

    private void ResetThumbPosition()
    {
        if (ScrollbarThumb?.RenderTransform is TransformGroup transformGroup)
        {
            foreach (var transform in transformGroup.Children)
            {
                if (transform is TranslateTransform translateTransform)
                {
                    translateTransform.X = 0;
                    break;
                }
            }
        }
    }

    private bool _isDraggingThumb = false;
    private Point _lastMousePosition;

    private void ScrollbarThumb_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingThumb = true;
        _lastMousePosition = e.GetPosition(ScrollbarTrack);
        ScrollbarThumb.CaptureMouse();
        e.Handled = true;
    }

    private void ScrollbarThumb_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_isDraggingThumb || GameScrollViewer == null || ScrollbarTrack == null) return;

        Point currentPosition = e.GetPosition(ScrollbarTrack);
        double deltaX = currentPosition.X - _lastMousePosition.X;

        double extentWidth = GameScrollViewer.ExtentWidth;
        double viewportWidth = GameScrollViewer.ViewportWidth;
        double scrollableWidth = extentWidth - viewportWidth;

        double maxThumbX = ScrollbarTrack.ActualWidth - ScrollbarThumb.Width;

        if (maxThumbX > 0 && scrollableWidth > 0)
        {
            double deltaOffset = (deltaX / maxThumbX) * scrollableWidth;
            GameScrollViewer.ScrollToHorizontalOffset(GameScrollViewer.HorizontalOffset + deltaOffset);
        }

        _lastMousePosition = currentPosition;
        e.Handled = true;
    }

    private void ScrollbarThumb_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDraggingThumb)
        {
            _isDraggingThumb = false;
            ScrollbarThumb.ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    // ═══════════════════════════════════════════════════════════════
    // 温度仪表 — 15 色块 + 渐变色彩
    // ═══════════════════════════════════════════════════════════════
    // 温度以 15 个 Path 色块呈现，每块代表 6°C（满量程 90°C，模拟 0~120°C）
    // 颜色渐变分三段：
    //   块 0~1   → 绿色 (34,197,94)
    //   块 2~8   → 绿到橙过渡（线性插值）
    //   块 9~14  → 橙到红过渡（234,179,8 → 185,28,28）

    /// <summary>
    /// 初始化温度仪表：收集 15 个色块引用并刷新初始显示
    /// </summary>
    private void InitializeTemperatureGauge()
    {
        _temperatureBlocks = new[] { TempBlock0, TempBlock1, TempBlock2, TempBlock3, TempBlock4, 
                                      TempBlock5, TempBlock6, TempBlock7, TempBlock8, TempBlock9,
                                      TempBlock10, TempBlock11, TempBlock12, TempBlock13, TempBlock14 };
        UpdateTemperatureDisplay(_temperatureValue);
    }

    /// <summary>
    /// 外部调用接口：设置温度值并刷新显示（文本按协议有符号值显示，色块按 0~120℃ 边界显示）
    /// </summary>
    public void SetTemperature(double value)
    {
        _temperatureValue = value;
        UpdateTemperatureDisplay(_temperatureValue);
    }

    private void UpdateTemperatureDisplay(double temperature)
    {
        if (_temperatureBlocks == null || TemperatureText == null) return;
        
        // 温度文本按协议有符号值原样显示（offset 29 为 -128~127℃），
        // 色块刻度范围固定为 0~120℃，超出范围时只按边界点亮
        TemperatureText.Text = ((int)temperature).ToString();
        
        var displayTemperature = Math.Clamp(temperature, 0, MaxTemperature);
        var activeBlockCount = (int)Math.Ceiling(displayTemperature / TemperaturePerBlock);
        activeBlockCount = Math.Min(activeBlockCount, TemperatureBlockCount);
        
        for (int i = 0; i < TemperatureBlockCount; i++)
        {
            if (i < activeBlockCount)
            {
                _temperatureBlocks[i].Fill = GetTemperatureBlockColor(i);
            }
            else
            {
                _temperatureBlocks[i].Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#1F2937"));
            }
        }
    }

    /// <summary>
    /// 获取指定色块的渐变颜色：块 0~1 绿色，块 2~8 绿→橙，块 9~14 橙→红
    /// 使用线性插值实现三区段颜色平滑过渡
    /// </summary>
    private SolidColorBrush GetTemperatureBlockColor(int blockIndex)
    {
        Color color;
        
        if (blockIndex <= 1)
        {
            color = Color.FromRgb(34, 197, 94);
        }
        else if (blockIndex <= 8)
        {
            var t = (blockIndex - 2) / 6.0;
            var r = (byte)(34 + (234 - 34) * t);
            var g = (byte)(197 + (179 - 197) * t);
            var b = (byte)(94 + (8 - 94) * t);
            color = Color.FromRgb(r, g, b);
        }
        else
        {
            var t = (blockIndex - 8) / 6.0;
            var r = (byte)(234 + (185 - 234) * t);
            var g = (byte)(179 + (28 - 179) * t);
            var b = (byte)(8 + (28 - 8) * t);
            color = Color.FromRgb(r, g, b);
        }
        
        return new SolidColorBrush(color);
    }

    // ═══════════════════════════════════════════════════════════════
    // 力反馈弧形仪表
    // ═══════════════════════════════════════════════════════════════
    // 圆弧形仪表盘，从 135°（左下）起始，覆盖 270° 弧长
    // 坐标计算：X = centerX + radius * cos(rad)，Y = centerY + radius * sin(rad)
    // WPF 中 Y 轴向下为正，因此 startAngle=135° 指向左下，顺时针方向覆盖
    // IsLargeArc 标志：当弧角 > 180° 时设为 true

    /// <summary>
    /// 初始化力反馈仪表：绘制背景弧线并设置初始值
    /// </summary>
    private void InitializeForceFeedbackGauge()
    {
        DrawBackgroundArc();
        UpdateForceFeedbackArc(_forceFeedbackValue);
    }

    /// <summary>
    /// 绘制背景弧线（灰色底弧），计算起始/终止点的直角坐标放置 PathSegment
    /// </summary>
    private void DrawBackgroundArc()
    {
        if (BackgroundArcSegment == null || BackgroundArcFigure == null) return;

        var startAngleRad = GaugeStartAngle * Math.PI / 180;
        var endAngleRad = (GaugeStartAngle + GaugeTotalAngle) * Math.PI / 180;

        var startX = GaugeCenterX + GaugeRadius * Math.Cos(startAngleRad);
        var startY = GaugeCenterY + GaugeRadius * Math.Sin(startAngleRad);
        var endX = GaugeCenterX + GaugeRadius * Math.Cos(endAngleRad);
        var endY = GaugeCenterY + GaugeRadius * Math.Sin(endAngleRad);

        BackgroundArcFigure.StartPoint = new Point(startX, startY);
        BackgroundArcSegment.Point = new Point(endX, endY);
        BackgroundArcSegment.Size = new Size(GaugeRadius, GaugeRadius);
        BackgroundArcSegment.IsLargeArc = GaugeTotalAngle > 180;
    }

    /// <summary>
    /// 外部调用接口：设置力反馈值并刷新弧形显示（值会被 Clamp 到 0~100）
    /// </summary>
    public void SetForceFeedbackValue(double value)
    {
        _forceFeedbackValue = Math.Clamp(value, 0, 100);
        UpdateForceFeedbackArc(_forceFeedbackValue);
    }

    private void UpdateForceFeedbackArc(double value)
    {
        if (DynamicArcSegment == null || DynamicArcFigure == null || ForceFeedbackText == null) return;
        
        value = Math.Clamp(value, 0, 100);
        
        var angle = (value / 100.0) * GaugeTotalAngle;
        var endAngle = GaugeStartAngle + angle;
        
        var startAngleRad = GaugeStartAngle * Math.PI / 180;
        var endAngleRad = endAngle * Math.PI / 180;
        
        var startX = GaugeCenterX + GaugeRadius * Math.Cos(startAngleRad);
        var startY = GaugeCenterY + GaugeRadius * Math.Sin(startAngleRad);
        var endX = GaugeCenterX + GaugeRadius * Math.Cos(endAngleRad);
        var endY = GaugeCenterY + GaugeRadius * Math.Sin(endAngleRad);
        
        DynamicArcFigure.StartPoint = new Point(startX, startY);
        DynamicArcSegment.Point = new Point(endX, endY);
        DynamicArcSegment.Size = new Size(GaugeRadius, GaugeRadius);
        DynamicArcSegment.IsLargeArc = angle > 180;
        
        ForceFeedbackText.Text = value.ToString("F1");
    }

    // ═══════════════════════════════════════════════════════════════
    // Banner 轮播
    // ═══════════════════════════════════════════════════════════════
    // 3 张 Slide 使用 Canvas.Left 定位并排排列，通过双动画实现滑动切换效果
    // 切换逻辑：当前页向左滑出，目标页从右侧滑入（向前）或左侧滑入（向后）
    // CubicEase EaseOut 缓动函数提供自然减速效果
    // 自动播放周期 5s，手动切换后重置计时器

    private void CarouselContainer_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateSlideWidths();
        if (!_isAnimating)
        {
            PositionSlide(_currentSlide, 0);
        }
    }

    private void CarouselContainer_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_isAnimating || _slides == null) return;
        
        e.Handled = true;
        ResetAutoPlayTimer();
        
        if (e.Delta > 0)
        {
            GoToPrevSlide();
        }
        else
        {
            GoToNextSlide();
        }
    }

    private void UpdateSlideWidths()
    {
        var width = CarouselContainer.ActualWidth;
        foreach (var slide in _slides ?? Array.Empty<Border>())
        {
            slide.Width = width;
        }
    }

    private void InitializeSlidePositions()
    {
        PositionSlide(0, 0);
        PositionSlide(1, CarouselContainer.ActualWidth);
        PositionSlide(2, CarouselContainer.ActualWidth * 2);
    }

    private void PositionSlide(int slideIndex, double position)
    {
        if (_slides == null || slideIndex < 0 || slideIndex >= _slides.Length) return;
        Canvas.SetLeft(_slides[slideIndex], position);
    }

    private void StartAutoPlay()
    {
        _autoPlayTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(AutoPlayInterval)
        };
        _autoPlayTimer.Tick += AutoPlayTimer_Tick;
        _autoPlayTimer.Start();
    }

    private void AutoPlayTimer_Tick(object? sender, EventArgs e)
    {
        GoToNextSlide();
    }

    private void GoToNextSlide()
    {
        if (_isAnimating || _slides == null) return;
        
        var nextSlide = (_currentSlide + 1) % SlideCount;
        AnimateTransition(nextSlide, true);
    }

    private void GoToPrevSlide()
    {
        if (_isAnimating || _slides == null) return;
        
        var prevSlide = (_currentSlide - 1 + SlideCount) % SlideCount;
        AnimateTransition(prevSlide, false);
    }

    private void GoToSlide(int targetIndex)
    {
        if (_isAnimating || _slides == null || targetIndex == _currentSlide) return;
        
        var diff = targetIndex - _currentSlide;
        var goForward = diff > 0 || (diff == -2);
        
        AnimateTransition(targetIndex, goForward);
    }

    private async void AnimateTransition(int targetIndex, bool goForward)
    {
        if (_slides == null) return;
        
        _isAnimating = true;
        var previousSlide = _currentSlide;
        _currentSlide = targetIndex;
        UpdateIndicators();
        
        var slideWidth = CarouselContainer.ActualWidth;
        var multiplier = goForward ? 1 : -1;
        
        PositionSlide(targetIndex, slideWidth * multiplier);
        
        var currentAnim = new DoubleAnimation
        {
            From = 0,
            To = -slideWidth * multiplier,
            Duration = TimeSpan.FromSeconds(AnimationDuration),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        
        var targetAnim = new DoubleAnimation
        {
            From = slideWidth * multiplier,
            To = 0,
            Duration = TimeSpan.FromSeconds(AnimationDuration),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        
        _slides[previousSlide].BeginAnimation(Canvas.LeftProperty, currentAnim);
        _slides[targetIndex].BeginAnimation(Canvas.LeftProperty, targetAnim);
        
        await Task.Delay(TimeSpan.FromSeconds(AnimationDuration));
        _isAnimating = false;
    }

    private void UpdateIndicators()
    {
        if (_indicators == null) return;
        
        for (int i = 0; i < _indicators.Length; i++)
        {
            _indicators[i].Opacity = (i == _currentSlide) ? 1.0 : 0.5;
        }
    }

    private void Indicator_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is Border border && border.Tag is string tag && int.TryParse(tag, out int index))
        {
            ResetAutoPlayTimer();
            GoToSlide(index);
        }
    }

    private static readonly HttpClient _bannerImageClient = new() { Timeout = TimeSpan.FromSeconds(15) };

    private async Task LoadBannersAsync()
    {
        try
        {
            if (_gameDataService == null) return;
            _banners = await _gameDataService.GetBannersAsync();

            if (_banners.Count > 0)
                await UpdateCarouselImagesAsync();
        }
        catch
        {
            // Silently fail — banners are cosmetic
        }
    }

    private async Task UpdateCarouselImagesAsync()
    {
        if (_banners == null || _slideImages == null) return;

        for (int i = 0; i < SlideCount && i < _banners.Count; i++)
        {
            try
            {
                var bytes = await _bannerImageClient.GetByteArrayAsync(_banners[i].ImageUrl);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = new System.IO.MemoryStream(bytes);
                bitmap.EndInit();
                bitmap.Freeze();
                _slideImages[i].Source = bitmap;
            }
            catch
            {
                // Keep default image on failure
            }
        }
    }

    private void Slide_Click(object sender, MouseButtonEventArgs e)
    {
        if (_banners == null || _banners.Count == 0) return;
        if (sender is Border border && border.Tag is string tag && int.TryParse(tag, out int index))
        {
            if (index < _banners.Count && !string.IsNullOrWhiteSpace(_banners[index].LinkUrl))
            {
                try
                {
                    var url = _banners[index].LinkUrl;
                    // 仅允许 http/https 协议，防止 file:// 或命令注入
                    if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                        url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = url,
                            UseShellExecute = true
                        });
                    }
                }
                catch
                {
                    // Silently fail if browser can't open
                }
            }
        }
    }

    private void ResetAutoPlayTimer()
    {
        _autoPlayTimer?.Stop();
        _autoPlayTimer?.Start();
    }

    // ═══════════════════════════════════════════════════════════════
    // 方向盘 — 34 段圆环刻度
    // ═══════════════════════════════════════════════════════════════
    // 在 Canvas 上以圆心为中心，34 个 Rectangle 以弧度排列成圆形刻度盘
    // 角度计算：angleRad = i * 360° / 34 转为弧度，使用 cos/sin 计算 X/Y 偏移
    // 左右（3/9 点）标记段（i=0 和 i=17）使用更宽的 27.52px 刻度
    // 段 0~17 为下半圈亮红（198,14,14），段 18~33 为上半圈暗红（91,35,36）
    // 每个段通过 RotateTransform 绕自身中心旋转，实现切向排列
    // 方向旋转度数由 SteeringWheelRotate.Angle 控制，模拟 ±900° 转向

    /// <summary>
    /// 初始化方向盘：动态创建 34 个 Rectangle 刻度段，以圆形分布排列在 Canvas 上
    /// </summary>
    private void InitializeSteeringWheel()
    {
        if (SteeringWheelCanvas == null) return;
        
        _steeringWheelSegments = new Rectangle[SteeringWheelSegmentCount];
        var canvasCenterX = SteeringWheelCanvas.Width / 2;
        var canvasCenterY = SteeringWheelCanvas.Height / 2;
        
        for (int i = 0; i < SteeringWheelSegmentCount; i++)
        {
            var angleDeg = i * 360.0 / SteeringWheelSegmentCount;
            var angleRad = angleDeg * Math.PI / 180;
            
            Color segmentColor;
            double segmentWidth;
            
            if (i == 0 || i == 17)
            {
                segmentWidth = 27.52;
                segmentColor = Color.FromRgb(198, 14, 14);
            }
            else if (i >= 18 && i <= 33)
            {
                segmentWidth = SteeringWheelSegmentWidth;
                segmentColor = Color.FromRgb(91, 35, 36);
            }
            else
            {
                segmentWidth = SteeringWheelSegmentWidth;
                segmentColor = Color.FromRgb(198, 14, 14);
            }
            
            var segment = new Rectangle
            {
                Width = segmentWidth,
                Height = SteeringWheelSegmentHeight,
                Fill = new SolidColorBrush(segmentColor),
                RadiusX = 2,
                RadiusY = 2,
                RenderTransform = new RotateTransform
                {
                    Angle = angleDeg,
                    CenterX = segmentWidth / 2,
                    CenterY = SteeringWheelSegmentHeight / 2
                }
            };
            
            var x = canvasCenterX + SteeringWheelRadius * Math.Cos(angleRad) - segmentWidth / 2;
            var y = canvasCenterY + SteeringWheelRadius * Math.Sin(angleRad) - SteeringWheelSegmentHeight / 2;
            
            Canvas.SetLeft(segment, x);
            Canvas.SetTop(segment, y);
            
            SteeringWheelCanvas.Children.Add(segment);
            _steeringWheelSegments[i] = segment;
        }
    }

    /// <summary>
    /// 外部调用接口：设置方向盘角度值（限制在 ±900° 范围内）
    /// </summary>
    public void SetSteeringAngle(double angle)
    {
        _steeringAngle = Math.Clamp(angle, -MaxSteeringAngle, MaxSteeringAngle);
        UpdateSteeringWheel(_steeringAngle);
    }

    private void UpdateSteeringWheel(double angle)
    {
        if (SteeringAngleText == null || SteeringWheelRotate == null) return;
        
        SteeringAngleText.Text = $"{(int)angle}°";
        
        SteeringWheelRotate.Angle = angle;
    }

    // ═══════════════════════════════════════════════════════════════
    // 踏板位置显示 — 离合器 / 刹车 / 油门
    // ═══════════════════════════════════════════════════════════════
    // 三个 Rectangle Fill 控件，高度按 0~100% 比例映射到 PedalBottomMargin ~ PedalHeight
    // 即 Clamp(pedalBottomMargin + (pedalHeight - pedalBottomMargin) * value/100)

    /// <summary>
    /// 外部调用接口：同时设置离合器、刹车、油门三个踏板值（均 Clamp 到 0~100）
    /// </summary>
    public void SetPedalValues(double clutch, double brake, double throttle)
    {
        _clutchValue = Math.Clamp(clutch, 0, 100);
        _brakeValue = Math.Clamp(brake, 0, 100);
        _throttleValue = Math.Clamp(throttle, 0, 100);
        
        UpdatePedalDisplay(_clutchValue, _brakeValue, _throttleValue);
    }

    private void UpdatePedalDisplay(double clutch, double brake, double throttle)
    {
        if (ClutchFill == null || BrakeFill == null || ThrottleFill == null) return;
        
        var minHeight = PedalBottomMargin;
        var maxHeight = PedalHeight;
        
        var clutchHeight = minHeight + (maxHeight - minHeight) * (clutch / 100.0);
        var brakeHeight = minHeight + (maxHeight - minHeight) * (brake / 100.0);
        var throttleHeight = minHeight + (maxHeight - minHeight) * (throttle / 100.0);
        
        ClutchFill.Height = clutchHeight;
        BrakeFill.Height = brakeHeight;
        ThrottleFill.Height = throttleHeight;
    }

    // ═══════════════════════════════════════════════════════════════
    // 游戏列表 — 启动游戏与悬浮位移
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// 游戏启动按钮：根据 LaunchMode 使用 Steam 或自定义路径启动游戏
    /// 失败时弹出全局错误对话框
    /// </summary>
    private void LaunchButton_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;

        if (sender is FrameworkElement element && element.DataContext is GameItem gameItem)
        {
            var mode = gameItem.LaunchMode == LaunchModeUdf.CustomPath ? LaunchMode.CustomPath : LaunchMode.Steam;
            if (GameLauncher.Launch(gameItem, mode))
            {
                _gameDataService?.SaveUserData(gameItem);
                return;
            }
        }

        ShowLaunchErrorDialog();
    }

    private void ShowLaunchErrorDialog()
    {
        if (Window.GetWindow(this) is MainWindow mainWindow)
        {
            var dialog = mainWindow.GlobalDialogControl;

            dialog.Title = LocalizationService.Instance["Dialog.LaunchFailed"];
            dialog.ShowIcon = true;
            dialog.ClearButtons();

            dialog.DialogContent = new TextBlock
            {
                Text = LocalizationService.Instance["Dialog.LaunchFailedMessage"],
                FontSize = 22,
                Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                FontWeight = FontWeights.Regular
            };

            dialog.AddButton(LocalizationService.Instance["Dialog.Restart"], (s, args) =>
            {
                dialog.Hide();
            }, isPrimary: true);

            dialog.AddButton(LocalizationService.Instance["Dialog.Cancel"], (s, args) =>
            {
                dialog.Hide();
            });

            dialog.Show();
        }
    }

    /// <summary>
    /// 鼠标进入游戏卡片时，将其右侧所有兄弟元素向右偏移 8.12px，形成悬浮展开效果
    /// </summary>
    private void CardRoot_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is GameItem gameItem)
        {
            int hoveredIndex = _gameList?.IndexOf(gameItem) ?? -1;
            if (hoveredIndex >= 0)
            {
                ShiftRightSiblings(hoveredIndex, 8.12);
            }
        }
    }

    /// <summary>
    /// 鼠标离开游戏卡片时，将右侧兄弟元素复位到偏移量 0
    /// </summary>
    private void CardRoot_MouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is FrameworkElement element && element.DataContext is GameItem gameItem)
        {
            int hoveredIndex = _gameList?.IndexOf(gameItem) ?? -1;
            if (hoveredIndex >= 0)
            {
                ShiftRightSiblings(hoveredIndex, 0);
            }
        }
    }

    private void ShiftRightSiblings(int startIndex, double offsetX)
    {
        if (GameListItemsControl == null || _gameList == null) return;

        var duration = new Duration(TimeSpan.FromSeconds(0.3));
        var easing = new CubicEase { EasingMode = EasingMode.EaseOut };

        for (int i = startIndex + 1; i < _gameList.Count; i++)
        {
            if (GameListItemsControl.ItemContainerGenerator.ContainerFromIndex(i) is UIElement container)
            {
                if (container.RenderTransform is not TranslateTransform)
                {
                    container.RenderTransform = new TranslateTransform();
                }

                var transform = (TranslateTransform)container.RenderTransform;
                var anim = new DoubleAnimation
                {
                    To = offsetX,
                    Duration = duration,
                    EasingFunction = easing
                };

                transform.BeginAnimation(TranslateTransform.XProperty, anim);
            }
        }
    }

    /// <summary>
    /// 首页设备卡片的 Group.svg 图标点击事件。
    /// Tag="0"=基座, Tag="1"=面盘, Tag="2"=踏板 → 跳转对应设备参数界面。
    /// </summary>
    private void GroupIcon_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement element || element.Tag is not string tag) return;
        if (!int.TryParse(tag, out int tabIndex)) return;

        var mainWindow = Application.Current.MainWindow as HITAPEX.MainWindow;
        if (mainWindow?.DataContext is not HITAPEX.ViewModels.MainWindowViewModel viewModel) return;

        // 导航到设备页面
        var deviceItem = viewModel.NavigationItems.FirstOrDefault(n => n.Name == "Device");
        if (deviceItem == null) return;

        // 先告知已缓存的 DeviceUserControl 期望跳转的目标子页，
        // 使其在进入设备界面时直接展示该页，避免先默认显示最上方已连接页再二次跳转
        if (viewModel.GetView("Device") is DeviceUserControl cachedDeviceView)
            cachedDeviceView.SetPendingTab(tabIndex);

        // 导航到设备页面（DeviceUserControl 会在加载刷新时消费 pendingTab）
        viewModel.SelectedNavigationItem = deviceItem;

        e.Handled = true;
    }
}
