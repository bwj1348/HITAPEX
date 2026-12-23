using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using HITAPEX.Models;
using HITAPEX.Models.Usb;
using HITAPEX.Services;
using HITAPEX.Services.Data.Api;
using HITAPEX.Services.Usb;
using SharpVectors.Converters;

namespace HITAPEX.Views;

/// <summary>
/// 固件更新设备列表项的数据模型。
/// 每个实例表示设备列表中的一行，包含设备类型、型号、序列号、当前版本、
/// 更新状态、按钮样式、更新描述等信息，同时保存固件更新流程所需的内部字段。
/// </summary>
public class DeviceItem
{
    public string DeviceType { get; set; }
    public string Model { get; set; }
    public string SerialNumber { get; set; }
    public string CurrentVersion { get; set; }
    public string Status { get; set; }
    public Brush ButtonBackground { get; set; }
    public ICommand UpdateCommand { get; set; }
    public string UpdateDescription { get; set; }

    /// <summary>固件列表第一列的设备图标（按设备类型区分）</summary>
    public Uri? DeviceIcon { get; set; }

    // Internal fields for firmware update flow
    public UsbDeviceInfo? UsbDevice { get; set; }
    /// <summary>主控芯片（面盘/踏板即其主固件）的推荐固件</summary>
    public FirmwareVersionInfo? FirmwareInfo { get; set; }
    /// <summary>基座蓝牙芯片的推荐固件</summary>
    public FirmwareVersionInfo? BluetoothFirmwareInfo { get; set; }
    /// <summary>本次是否需要更新主控芯片</summary>
    public bool HasMainControllerUpdate { get; set; }
    /// <summary>本次是否需要更新蓝牙芯片</summary>
    public bool HasBluetoothUpdate { get; set; }
    public byte[]? FirmwareData { get; set; }
    public int DeviceIndex { get; set; }
}

/// <summary>
/// 设置页面的用户控件，包含两个选项卡：
///   1. SystemSettings（系统设置） - 开机自启动、语言切换、软件版本更新
///   2. FirmwareUpdate（固件更新） - 已连接设备列表的固件版本检查与 OTA 刷写
/// </summary>
public partial class SettingsUserControl : UserControl
{
    // ════════════════════════════════════════════════════════════════
    // 字段
    // ════════════════════════════════════════════════════════════════

    private DateTime? _lastCheckUpdateTime;
    private DateTime? _firmwareLastCheckTime;
    private bool _isNewVersionDetected;
    private bool _isUpdating;
    private int _updateProgress;
    private bool _isFirmwareChecking;
    private bool _isFirmwareUpdating;
    private CancellationTokenSource? _updateCts;          // 软件更新专用
    private CancellationTokenSource? _firmwareUpdateCts;  // 固件更新专用
    private bool _hasCheckedFirmware;
    /// <summary>按 "VID:PID" 缓存的推荐固件查询结果，避免同一轮检查重复请求</summary>
    private readonly Dictionary<string, FirmwareQueryResult> _firmwareQueries = new();
    private ClientInstallerInfo? _latestInstaller;
    private string? _installerPath;
    public ObservableCollection<DeviceItem> DeviceList { get; set; }

    // ════════════════════════════════════════════════════════════════
    // 构造函数与初始化
    // ════════════════════════════════════════════════════════════════

    public SettingsUserControl()
    {
        InitializeComponent();
        SetupKeyboardNavigation();
        InitializeDeviceList();
        LocalizationService.Instance.PropertyChanged += OnLocalizationChanged;

        // 监听登录状态变化
        if (App.UserApi != null)
            App.UserApi.LoginStateChanged += OnLoginStateChanged;
    }

    private void OnLoginStateChanged()
    {
        // 非阻塞封送：后台线程触发时排队刷新（启动阶段同步 Invoke 会阻塞恢复链），UI 线程直接刷新
        if (Dispatcher.CheckAccess())
            RefreshLoginState();
        else
            Dispatcher.BeginInvoke(RefreshLoginState);
    }

    /// <summary>
    /// 语言切换时清空缓存数据并重置更新状态，确保下次检查时获取正确语言的日志。
    /// </summary>
    private void OnLocalizationChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // 语言切换时清空所有与语言相关的缓存数据
        _latestInstaller = null;
        _installerPath = null;
        _firmwareQueries.Clear();
        _isNewVersionDetected = false;
        _isDownloaded = false;
        _isUpdating = false;
        _updateProgress = 0;

        // 仅当控件已加载时才更新 UI（首次加载前不操作 UI 元素）
        if (IsLoaded)
        {
            NewVersionPanel.Visibility = Visibility.Collapsed;
            UpdateButtonText("Settings.CheckUpdate");
            UpdateProgress(100, false);
            UpdateLastCheckTimeDisplay();
            UpdateFirmwareLastCheckTimeDisplay();

            // 如果之前已检查过固件，重新构建列表以显示正确语言的标签
            if (_hasCheckedFirmware)
            {
                _ = Dispatcher.BeginInvoke(new Func<Task>(() => CheckFirmwareUpdatesAsync()),
                    System.Windows.Threading.DispatcherPriority.Background);
            }
        }
    }

    // ════════════════════════════════════════════════════════════════
    // 设备列表管理
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 初始化固件更新页面的设备列表 ObservableCollection，并绑定到 ItemsControl。
    /// </summary>
    private void InitializeDeviceList()
    {
        DeviceList = new ObservableCollection<DeviceItem>();
        DeviceListItems.ItemsSource = DeviceList;
    }

    /// <summary>
    /// 弹出固件更新确认对话框，显示设备型号和更新日志，用户可选择立即更新或稍后更新。
    /// </summary>
    private void ShowUpdateDialog(DeviceItem device)
    {
        if (device == null) return;
        if (device.FirmwareInfo == null && device.BluetoothFirmwareInfo == null) return;
        if (!device.HasMainControllerUpdate && !device.HasBluetoothUpdate) return;

        var parentWindow = Window.GetWindow(this);
        if (parentWindow is MainWindow mainWindow)
        {
            var dialog = mainWindow.GlobalDialog;
            var deviceName = device.FirmwareInfo?.DeviceName ?? device.BluetoothFirmwareInfo?.DeviceName ?? device.Model;
            dialog.Title = string.Format(LocalizationService.Instance["Firmware.UpdatePrompt"], deviceName);
            dialog.ClearButtons();

            var scrollViewer = new ScrollViewer
            {
                MaxHeight = 300,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 20, 0, 20)
            };

            var descText = new TextBlock
            {
                Text = device.UpdateDescription,
                Foreground = new SolidColorBrush(Color.FromRgb(255, 255, 255)),
                FontSize = 22,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Left,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                LineHeight = 32,
                Margin = new Thickness(0, 0, 0, 0)
            };

            scrollViewer.Content = descText;
            dialog.DialogContent = scrollViewer;

            dialog.AddButton(LocalizationService.Instance["Firmware.UpdateNow"], async (s, e) =>
            {
                dialog.Hide();
                await StartDeviceUpdateAsync(device);
            }, true);

            dialog.AddButton(LocalizationService.Instance["Firmware.UpdateLater"], (s, e) =>
            {
                dialog.Hide();
            }, false);

            dialog.Show();
        }
    }

    // ════════════════════════════════════════════════════════════════
    // 固件更新对话框与刷写流程
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 单设备固件更新的入口，转发到内部方法并以非批量模式执行。
    /// </summary>
    private async Task StartDeviceUpdateAsync(DeviceItem device) =>
        await StartDeviceUpdateInternalAsync(device, fromBatch: false);

    /// <summary>
    /// 固件更新核心流程（单设备）：
    ///   1. 构建进度对话框 UI（标题、进度条、警告文本，全部以代码动态创建）
    ///   2. 下载固件（占整体进度的前 20%）
    ///   3. 通过 FirmwareUpdater 刷写固件（20%-100%）
    ///   4. 更新完成后延迟最多 15 秒刷新设备列表，避免刷新到复位中的设备
    /// 参数 fromBatch 为 true 时表示批量更新中某一步，不在此方法内设置/清除全局锁。
    /// </summary>
    private async Task StartDeviceUpdateInternalAsync(DeviceItem device, bool fromBatch)
    {
        if (device?.UsbDevice == null) return;
        if (!device.HasMainControllerUpdate && !device.HasBluetoothUpdate) return;
        if (!fromBatch && _isFirmwareUpdating) return;

        var parentWindow = Window.GetWindow(this);
        if (parentWindow is not MainWindow mainWindow) return;

        if (!fromBatch)
        {
            _isFirmwareUpdating = true;
            _firmwareUpdateCts = new CancellationTokenSource();
        }

        var usbDevice = device.UsbDevice;
        var firmwareInfo = device.FirmwareInfo;
        var deviceName = device.Model ?? firmwareInfo?.DeviceName ?? LocalizationService.Instance["Settings.Device"];

        device.Status = LocalizationService.Instance["Firmware.Updating"];

        // Build the progress dialog UI (保持原始样式)
        var progressDialog = mainWindow.GlobalDialog;
        progressDialog.ClearButtons();
        progressDialog.Title = string.Empty;
        progressDialog.ShowIcon = false;

        var mainContainer = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top
        };
        mainContainer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        mainContainer.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Title
        var titleCanvas = new Canvas { Height = 50, Margin = new Thickness(0, 0, 0, 64), ClipToBounds = false };
        var shadowGradient = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 0), MappingMode = BrushMappingMode.Absolute
        };
        shadowGradient.GradientStops.Add(new GradientStop(Color.FromRgb(198, 14, 14), 0));
        shadowGradient.GradientStops.Add(new GradientStop(Color.FromRgb(96, 7, 7), 1));

        var titleShadow = new TextBlock
        {
            Text = string.Format(LocalizationService.Instance["Firmware.UpdatingDevice"], deviceName),
            FontSize = 36, FontWeight = FontWeights.Black, FontStyle = FontStyles.Italic,
            FontFamily = new FontFamily(new Uri("pack://application:,,,/"), "./Assets/Fonts/#Orbitron"),
            Margin = new Thickness(4, 4, 0, 0), Foreground = shadowGradient
        };
        titleShadow.SizeChanged += (s, e) =>
        {
            shadowGradient.EndPoint = new Point(e.NewSize.Width, 0);
        };
        Canvas.SetLeft(titleShadow, 0); Canvas.SetTop(titleShadow, 0);
        titleCanvas.Children.Add(titleShadow);

        var titleMain = new TextBlock
        {
            Text = string.Format(LocalizationService.Instance["Firmware.UpdatingDevice"], deviceName),
            FontSize = 36, FontWeight = FontWeights.Black, FontStyle = FontStyles.Italic,
            FontFamily = new FontFamily(new Uri("pack://application:,,,/"), "./Assets/Fonts/#Orbitron"),
            Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238))
        };
        Canvas.SetLeft(titleMain, 0); Canvas.SetTop(titleMain, 0);
        titleCanvas.Children.Add(titleMain);

        Grid.SetRow(titleCanvas, 0);
        mainContainer.Children.Add(titleCanvas);

        // Progress bar border
        var progressBorder = new Grid { Width = 560, Height = 127 };
        var borderPath = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M559.9 0.0996094V117.959L550.959 126.9H0.0996094V9.04102L9.04102 0.0996094H559.9Z"),
            Stretch = Stretch.Fill,
            Stroke = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            StrokeThickness = 0.5,
            Fill = new SolidColorBrush(Color.FromArgb(3, 0, 0, 0))
        };
        progressBorder.Children.Add(borderPath);

        var progressContent = new Grid { Margin = new Thickness(10, 10, 10, 10) };
        progressContent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        progressContent.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        progressContent.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Row 0: Percentage with icon
        var percentBorder = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromRgb(217, 217, 217)),
            BorderThickness = new Thickness(0, 0, 0, 3),
            Margin = new Thickness(0, 0, 0, 4),
            Width = 125, Height = 36, HorizontalAlignment = HorizontalAlignment.Left
        };
        var percentPanel = new Grid();

        var combinedGradient = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(7.18, 0), MappingMode = BrushMappingMode.Absolute
        };
        combinedGradient.GradientStops.Add(new GradientStop(Color.FromRgb(255, 112, 114), 0));
        combinedGradient.GradientStops.Add(new GradientStop(Color.FromRgb(198, 14, 14), 1));

        var iconPath = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M21.5508 11.5859H14.3673L14.3673 17.379H21.5508L21.5508 11.5859Z M7.18359 11.5859H0.000145912L0.000145435 17.379H7.18359L7.18359 11.5859Z M7.18359 0H0.000145912L0.000145435 5.7931H7.18359L7.18359 0Z M14.3691 5.79297H7.18569L7.18569 11.5861H14.3691L14.3691 5.79297Z"),
            Fill = combinedGradient, Width = 22, Height = 18, Stretch = Stretch.Uniform,
            Margin = new Thickness(14, 0, 10, 0), Opacity = 0.8, HorizontalAlignment = HorizontalAlignment.Left
        };
        percentPanel.Children.Add(iconPath);

        var percentText = new TextBlock
        {
            Text = "0%", FontSize = 26, FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            FontFamily = new FontFamily(new Uri("pack://application:,,,/"), "./Assets/Fonts/#Orbitron"),
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 0, 14, 0)
        };
        percentPanel.Children.Add(percentText);

        percentBorder.Child = percentPanel;
        Grid.SetRow(percentBorder, 0);
        progressContent.Children.Add(percentBorder);

        // Row 1: Middle section with progress bar
        var middleSectionGrid = new Grid { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 0, 0) };
        middleSectionGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        middleSectionGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        middleSectionGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var cornerSize = 10.0;

        // Row 1a: Left top corner
        var leftTopCorner = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M9.65527 0V4.82715H4.82812V9.65527H0V0H9.65527Z"),
            Fill = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            Width = cornerSize, Height = cornerSize, Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom
        };
        Grid.SetRow(leftTopCorner, 0);
        middleSectionGrid.Children.Add(leftTopCorner);

        var updatingText = new TextBlock
        {
            Text = "UPDATING...",
            FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(198, 14, 14)),
            FontWeight = FontWeights.Bold,
            FontFamily = new FontFamily(new Uri("pack://application:,,,/"), "./Assets/Fonts/#Orbitron"),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(15.8, 0, 0, 0)
        };
        Grid.SetRow(updatingText, 0);
        middleSectionGrid.Children.Add(updatingText);

        var rightTopCorner = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M9.65527 0V9.65527H4.82715V4.82715H0V0H9.65527Z"),
            Fill = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            Width = cornerSize, Height = cornerSize, Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom
        };
        Grid.SetRow(rightTopCorner, 0);
        middleSectionGrid.Children.Add(rightTopCorner);

        // Row 1b: Progress bar
        var progressBarContainer = new Grid { Width = 541, Height = 12, Background = Brushes.Transparent };

        var overlayGrid = new Grid { Height = 7.72, VerticalAlignment = VerticalAlignment.Center };
        var colGreen = new ColumnDefinition { Width = new GridLength(0, GridUnitType.Star) };
        var colRed = new ColumnDefinition { Width = new GridLength(100, GridUnitType.Star) };
        overlayGrid.ColumnDefinitions.Add(colGreen);
        overlayGrid.ColumnDefinitions.Add(colRed);

        var greenBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        greenBrush.GradientStops.Add(new GradientStop(Color.FromRgb(17, 98, 47), 0));
        greenBrush.GradientStops.Add(new GradientStop(Color.FromRgb(76, 224, 131), 1));
        var greenRect = new Border { Background = greenBrush };
        Grid.SetColumn(greenRect, 0);
        overlayGrid.Children.Add(greenRect);

        var redBrush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        redBrush.GradientStops.Add(new GradientStop(Color.FromRgb(198, 14, 14), 0));
        redBrush.GradientStops.Add(new GradientStop(Color.FromRgb(96, 7, 7), 1));
        var redRect = new Border { Background = redBrush };
        Grid.SetColumn(redRect, 1);
        overlayGrid.Children.Add(redRect);

        progressBarContainer.Children.Add(overlayGrid);

        string gridData = "M7.4493 9.65529H3.50586L10.0783 1.93115H14.0217Z M0.438559 9.65529H-3.50488L3.06752 1.93115H7.01096Z M14.46 9.65529H10.5166L17.089 1.93115H21.0324Z M21.4669 9.65529H17.5234L24.0958 1.93115H28.0393Z M28.4796 9.65529H24.5361L31.1085 1.93115H35.052Z M35.4913 9.65529H31.5479L38.1203 1.93115H42.0637Z M42.502 9.65529H38.5586L45.131 1.93115H49.0744Z M49.5128 9.65529H45.5693L52.1417 1.93115H56.0852Z M56.5235 9.65529H52.5801L59.1525 1.93115H63.0959Z M63.5323 9.65529H59.5889L66.1613 1.93115H70.1047Z M70.546 9.65529H66.6025L73.1749 1.93115H77.1184Z M77.5548 9.65529H73.6113L80.1837 1.93115H84.1272Z M84.5655 9.65529H80.6221L87.1945 1.93115H91.1379Z M91.5743 9.65529H87.6309L94.2033 1.93115H98.1467Z M98.585 9.65529H94.6416L101.214 1.93115H105.157Z M105.596 9.65529H101.652L108.225 1.93115H112.168Z M112.608 9.65529H108.664L115.236 1.93115H119.18Z M119.62 9.65529H115.677L122.249 1.93115H126.193Z M126.627 9.65529H122.684L129.256 1.93115H133.199Z M133.638 9.65529H129.694L136.267 1.93115H140.21Z M140.65 9.65529H136.707L143.279 1.93115H147.223Z M147.66 9.65529H143.717L150.289 1.93115H154.233Z M154.669 9.65529H150.726L157.298 1.93115H161.241Z M161.682 9.65529H157.738L164.311 1.93115H168.254Z M168.691 9.65529H164.747L171.319 1.93115H175.263Z M175.701 9.65529H171.758L178.33 1.93115H182.274Z M182.714 9.65529H178.771L185.343 1.93115H189.286Z M189.726 9.65529H185.782L192.355 1.93115H196.298Z M196.734 9.65529H192.791L199.363 1.93115H203.307Z M203.743 9.65529H199.8L206.372 1.93115H210.316Z M210.756 9.65529H206.812L213.385 1.93115H217.328Z M217.765 9.65529H213.821L220.394 1.93115H224.337Z M224.774 9.65529H220.831L227.403 1.93115H231.347Z M231.787 9.65529H227.844L234.416 1.93115H238.36Z M238.798 9.65529H234.854L241.427 1.93115H245.37Z M245.807 9.65529H241.863L248.436 1.93115H252.379Z M252.819 9.65529H248.876L255.448 1.93115H259.392Z M259.828 9.65529H255.885L262.457 1.93115H266.401Z M266.84 9.65529H262.896L269.469 1.93115H273.412Z M273.851 9.65529H269.907L276.48 1.93115H280.423Z M280.861 9.65529H276.918L283.49 1.93115H287.434Z M287.872 9.65529H283.929L290.501 1.93115H294.445Z M294.883 9.65529H290.939L297.512 1.93115H301.455Z M301.893 9.65529H297.949L304.522 1.93115H308.465Z M308.903 9.65529H304.96L311.532 1.93115H315.476Z M315.912 9.65529H311.969L318.541 1.93115H322.485Z M322.923 9.65529H318.979L325.552 1.93115H329.495Z M329.934 9.65529H325.99L332.563 1.93115H336.506Z M336.942 9.65529H332.999L339.571 1.93115H343.515Z M343.956 9.65529H340.013L346.585 1.93115H350.529Z M350.965 9.65529H347.021L353.594 1.93115H357.537Z M357.978 9.65529H354.034L360.607 1.93115H364.55Z M364.99 9.65529H361.047L367.619 1.93115H371.563Z M371.997 9.65529H368.054L374.626 1.93115H378.57Z M379.009 9.65529H375.065L381.638 1.93115H385.581Z M386.02 9.65529H382.076L388.649 1.93115H392.592Z M393.028 9.65529H389.085L395.657 1.93115H399.601Z M400.037 9.65529H396.094L402.666 1.93115H406.61Z M407.05 9.65529H403.106L409.679 1.93115H413.622Z M414.061 9.65529H410.117L416.69 1.93115H420.633Z M421.072 9.65529H417.129L423.701 1.93115H427.645Z M428.081 9.65529H424.138L430.71 1.93115H434.654Z M435.096 9.65529H431.152L437.725 1.93115H441.668Z M442.107 9.65529H438.163L444.735 1.93115H448.679Z M449.113 9.65529H445.17L451.742 1.93115H455.686Z M456.124 9.65529H452.181L458.753 1.93115H462.697Z M463.134 9.65529H459.19L465.763 1.93115H469.706Z M470.143 9.65529H466.199L472.772 1.93115H476.715Z M477.155 9.65529H473.212L479.784 1.93115H483.728Z M484.166 9.65529H480.223L486.795 1.93115H490.739Z M491.177 9.65529H487.233L493.806 1.93115H497.749Z M498.191 9.65529H494.247L500.819 1.93115H504.763Z M505.199 9.65529H501.256L507.828 1.93115H511.772Z M512.21 9.65529H508.267L514.839 1.93115H518.782Z M519.221 9.65529H515.277L521.85 1.93115H525.793Z M526.232 9.65529H522.288L528.86 1.93115H532.804Z M533.239 9.65529H529.296L535.868 1.93115H539.812Z M540.252 9.65529H536.309L542.881 1.93115H546.824Z";
        var trackPath = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(gridData),
            Fill = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            Opacity = 0.3, Stretch = Stretch.None
        };
        progressBarContainer.Children.Add(trackPath);

        Grid.SetRow(progressBarContainer, 1);
        middleSectionGrid.Children.Add(progressBarContainer);

        // Row 1c: Left bottom corner + Please Wait + Right bottom corner
        var leftBottomCorner = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M4.82812 0V4.82715H9.65527V9.65527H0V0H4.82812Z"),
            Fill = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            Width = cornerSize, Height = cornerSize, Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetRow(leftBottomCorner, 2);
        middleSectionGrid.Children.Add(leftBottomCorner);

        var pleaseWaitPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(15.8, 0, 0, 0)
        };
        var pleaseWaitText = new TextBlock
        {
            Text = "Please Wait",
            FontSize = 12, FontWeight = FontWeights.Regular,
            FontFamily = new FontFamily(new Uri("pack://application:,,,/"), "./Assets/Fonts/#Orbitron"),
            Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            HorizontalAlignment = HorizontalAlignment.Left
        };
        pleaseWaitPanel.Children.Add(pleaseWaitText);
        var pleaseWaitLine = new Border
        {
            Width = 135, Height = 1,
            Background = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(4.3, 0, 0, 0)
        };
        pleaseWaitPanel.Children.Add(pleaseWaitLine);
        Grid.SetRow(pleaseWaitPanel, 2);
        middleSectionGrid.Children.Add(pleaseWaitPanel);

        var rightBottomCorner = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M9.65527 9.65527H0V4.82715H4.82715V0H9.65527V9.65527Z"),
            Fill = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            Width = cornerSize, Height = cornerSize, Stretch = Stretch.Fill,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top
        };
        Grid.SetRow(rightBottomCorner, 2);
        middleSectionGrid.Children.Add(rightBottomCorner);

        Grid.SetRow(middleSectionGrid, 1);
        progressContent.Children.Add(middleSectionGrid);

        // Row 2: Warning text
        var warningText = new TextBlock
        {
            Text = LocalizationService.Instance["Firmware.WarningMessage"],
            FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(10, 10, 10, 0)
        };
        Grid.SetRow(warningText, 2);
        progressContent.Children.Add(warningText);

        progressBorder.Children.Add(progressContent);
        Grid.SetRow(progressBorder, 1);
        mainContainer.Children.Add(progressBorder);

        progressDialog.DialogContent = mainContainer;
        progressDialog.Show();

        try
        {
            Debug.WriteLine($"[FirmwareUI] 开始更新 {deviceName}...");

            // 下载固件文件，占整体进度的前 20%（多文件时按文件均分）
            void SetProgress(int pct)
            {
                percentText.Text = $"{pct}%";
                colGreen.Width = new GridLength(pct, GridUnitType.Star);
                colRed.Width = new GridLength(100 - pct, GridUnitType.Star);
            }

            SetProgress(0);

            var firmwareApi = App.FirmwareApi;
            if (firmwareApi == null)
            {
                progressDialog.Hide();
                device.Status = LocalizationService.Instance["Firmware.ServiceUnavailable"];
                return;
            }

            var updateToken = _firmwareUpdateCts?.Token ?? CancellationToken.None;

            var isBase = DeviceRegistry.GetDeviceType(usbDevice.Vid, usbDevice.Pid) == DeviceType.Base;
            // 基座已处于主控更新模式时无法读取蓝牙信息包，只能更新主控
            var baseInUpdateMode = DeviceRegistry.IsUpdateMode(usbDevice.Vid, usbDevice.Pid);
            FirmwareFileInfo? bluetoothFile = null;
            FirmwareFileInfo? core1File = null;
            FirmwareFileInfo? core2File = null;
            FirmwareFileInfo? singleFile = null;
            var downloadItems = new List<(string Url, string Label, string Sha256)>();

            // 文件配置不合规时在下载前直接中止，避免把固件刷进错误的芯片；
            // 对外不暴露配置问题，状态按"无可用更新"处理
            void FailInvalidConfig(string detail)
            {
                Debug.WriteLine($"[FirmwareUI] 固件文件配置异常: {detail}");
                progressDialog.Hide();
                device.Status = LocalizationService.Instance["Firmware.AlreadyLatest"];
            }

            if (isBase)
            {
                if (device.HasBluetoothUpdate && !baseInUpdateMode && device.BluetoothFirmwareInfo != null)
                {
                    if (!device.BluetoothFirmwareInfo.TryGetSingleFile(out bluetoothFile, out var bluetoothError))
                    {
                        FailInvalidConfig(bluetoothError);
                        return;
                    }

                    downloadItems.Add((bluetoothFile!.Url, "蓝牙芯片", bluetoothFile.Sha256!));
                }

                if (device.HasMainControllerUpdate && firmwareInfo != null)
                {
                    if (!firmwareInfo.TryGetMainControllerFiles(out core1File, out core2File, out var mainError))
                    {
                        FailInvalidConfig(mainError);
                        return;
                    }

                    downloadItems.Add((core1File!.Url, "主控核心1", core1File.Sha256!));
                    downloadItems.Add((core2File!.Url, "主控核心2", core2File.Sha256!));
                }
            }
            else if (firmwareInfo != null)
            {
                if (!firmwareInfo.TryGetSingleFile(out singleFile, out var singleError))
                {
                    FailInvalidConfig(singleError);
                    return;
                }

                downloadItems.Add((singleFile!.Url, deviceName, singleFile.Sha256!));
            }

            var downloaded = new Dictionary<string, byte[]>();
            for (int i = 0; i < downloadItems.Count; i++)
            {
                var index = i;
                var (url, label, sha256) = downloadItems[i];
                var startPct = index * 100 / downloadItems.Count;
                var span = 100 / downloadItems.Count;
                var downloadProgress = new Progress<int>(p =>
                    Dispatcher.Invoke(() => SetProgress((startPct + p * span / 100) * 20 / 100)));

                Debug.WriteLine($"[FirmwareUI] 开始下载{label}固件: {url}");
                var download = await firmwareApi.DownloadFirmwareAsync(
                    url, sha256, downloadProgress, updateToken);

                if (!download.IsSuccess)
                {
                    Debug.WriteLine($"[FirmwareUI] {label}固件下载失败: {download.ErrorMessage}");
                    progressDialog.Hide();
                    // 校验不通过时提示重新下载；其余下载失败沿用原提示
                    device.Status = LocalizationService.Instance[
                        download.HashMismatch ? "Firmware.VerifyFailed" : "Firmware.DownloadFailed"];
                    return;
                }

                downloaded[url] = download.Data!;
                Debug.WriteLine($"[FirmwareUI] {label}固件下载并校验通过: {download.Data!.Length} 字节");
            }

            if (downloaded.Count == 0)
            {
                Debug.WriteLine("[FirmwareUI] 没有可下载的固件文件");
                progressDialog.Hide();
                device.Status = LocalizationService.Instance["Firmware.DownloadFailed"];
                return;
            }

            byte[]? GetDownloaded(FirmwareFileInfo? file) =>
                file != null && downloaded.TryGetValue(file.Url, out var data) ? data : null;

            SetProgress(20);

            // Step 2: Start firmware update via FirmwareUpdateService
            var firmwareUpdater = App.FirmwareUpdater;
            if (firmwareUpdater == null)
            {
                progressDialog.Hide();
                device.Status = LocalizationService.Instance["Firmware.ServiceUnavailable"];
                return;
            }

            // Update progress: 20% to 100% mapped from update progress (80% range)
            void OnUpdateProgress(FirmwareUpdateProgress progress)
            {
                Dispatcher.Invoke(() =>
                {
                    SetProgress(20 + progress.ProgressPercent * 80 / 100);

                    // 基座多组件刷写时在标题显示当前芯片
                    if (progress.ComponentCount > 1 && !string.IsNullOrEmpty(progress.ComponentName))
                    {
                        var title = string.Format(
                            LocalizationService.Instance["Firmware.UpdatingDevice"],
                            $"{deviceName} · {progress.ComponentName}");
                        titleMain.Text = title;
                        titleShadow.Text = title;
                    }
                });
            }

            firmwareUpdater.ProgressChanged += OnUpdateProgress;

            FirmwareUpdateResult result;
            try
            {
                if (isBase)
                {
                    // 只把实际下载成功的文件放进更新包，避免出现未刷写却显示新版本
                    var bluetoothData = GetDownloaded(bluetoothFile);
                    var core1Data = GetDownloaded(core1File);
                    var core2Data = GetDownloaded(core2File);

                    var package = new BaseFirmwareUpdatePackage
                    {
                        BluetoothData = bluetoothData,
                        BluetoothVersion = bluetoothData != null ? device.BluetoothFirmwareInfo?.Version : null,
                        Core1Data = core1Data,
                        Core2Data = core2Data,
                        MainControllerVersion = core1Data != null || core2Data != null ? firmwareInfo?.Version : null
                    };

                    result = await firmwareUpdater.UpdateBaseFirmwareAsync(usbDevice, package, updateToken);
                }
                else
                {
                    result = await firmwareUpdater.UpdateFirmwareAsync(
                        usbDevice, firmwareInfo!, GetDownloaded(singleFile)!, updateToken);
                }
            }
            finally
            {
                // 确保即使异常也会清理事件 handler
                firmwareUpdater.ProgressChanged -= OnUpdateProgress;
            }

            progressDialog.Hide();

            var disabledBrush = new SolidColorBrush(Color.FromArgb(77, 238, 238, 238));

            if (result.Success)
            {
                device.CurrentVersion = FormatUpdatedVersion(device, result);
                device.Status = LocalizationService.Instance["Firmware.UpdateComplete"];
                device.ButtonBackground = disabledBrush;
                device.HasMainControllerUpdate = false;
                device.HasBluetoothUpdate = false;
                Debug.WriteLine($"[FirmwareUI] {deviceName} 更新成功 -> {device.CurrentVersion}");

                // 更新已在设备侧完成，这里仅延迟刷新列表，
                // 避免在设备复位/重新枚举期间刷新到旧状态或空列表。
                _ = Task.Run(async () =>
                {
                    // 延迟刷新（最多 15 秒）
                    for (int i = 0; i < 15; i++)
                    {
                        await Task.Delay(1000);
                        var connected = App.UsbManager?.ConnectedDevices ?? new List<UsbDeviceInfo>().AsReadOnly();
                        // Check if the device (or a normal-mode device of same type) has appeared
                        if (connected.Any(d =>
                        {
                            var desc = DeviceRegistry.FindByVidPid(d.Vid, d.Pid);
                            return desc != null && desc.DeviceType == DeviceRegistry.GetDeviceType(usbDevice.Vid, usbDevice.Pid)
                                   && desc.IsNormalMode(d.Vid, d.Pid);
                        }))
                        {
                            Debug.WriteLine($"[FirmwareUI] 设备已以正常模式重新连接，刷新列表");
                            break;
                        }
                    }

                    // Refresh the device list on UI thread
                    await Dispatcher.InvokeAsync(async () =>
                    {
                        await CheckFirmwareUpdatesAsync();
                    });
                });
            }
            else
            {
                device.Status = string.Format(LocalizationService.Instance["Firmware.UpdateFailed"], result.ErrorMessage);
                Debug.WriteLine($"[FirmwareUI] {deviceName} 更新失败: {result.ErrorMessage}");
            }
        }
        catch (OperationCanceledException)
        {
            progressDialog.Hide();
            device.Status = LocalizationService.Instance["Firmware.UpdateCancelled"];
            Debug.WriteLine($"[FirmwareUI] {deviceName} 更新已取消");
        }
        catch (Exception ex)
        {
            progressDialog.Hide();
            device.Status = string.Format(LocalizationService.Instance["Firmware.UpdateException"], ex.Message);
            Debug.WriteLine($"[FirmwareUI] {deviceName} 更新异常: {ex.Message}");
        }
        finally
        {
            if (!fromBatch)
            {
                _isFirmwareUpdating = false;
                _firmwareUpdateCts?.Dispose();
                _firmwareUpdateCts = null;
            }
        }
    }

    /// <summary>
    /// 切换离开设置页（顶栏导航）时退出用户名编辑态，
    /// 避免返回设置页时仍停留在未保存的编辑界面。
    /// </summary>
    private void SettingsUserControl_Unloaded(object sender, RoutedEventArgs e)
    {
        if (UsernameEditBox.Visibility == Visibility.Visible)
            ExitUsernameEditMode();
    }

    private void SettingsUserControl_Loaded(object sender, RoutedEventArgs e)
    {
        Debug.WriteLine($"[SettingsUI] Loaded: _firstLoaded={_firstLoaded}, IsLoggedIn={App.UserApi?.IsLoggedIn}");

        if (_firstLoaded)
        {
            _firstLoaded = false;
            LoadSettings();
            UpdateLastCheckTimeDisplay();
            InitializeUpdateButton();
            UpdateFirmwareLastCheckTimeDisplay();
            RefreshLoginState();
        }
        else
        {
            // 切换回来时恢复按钮当前状态，同时刷新登录状态
            RestoreUpdateButtonState();
            RefreshLoginState();
        }
    }

    /// <summary>
    /// 从内存字段恢复按钮 UI 状态（切换页面再回来时调用）。
    /// </summary>
    private void RestoreUpdateButtonState()
    {
        if (_isUpdating)
        {
            // 正在下载中，恢复当前进度
            CheckUpdateButton.IsEnabled = false;
            UpdateProgress(_updateProgress, false);
            UpdateButtonTextRaw($"{_updateProgress}%");
        }
        else if (_isDownloaded)
        {
            // 已下载完成
            CheckUpdateButton.IsEnabled = true;
            UpdateButtonText("Settings.InstallNow");
            UpdateProgress(100, false);
            NewVersionPanel.Visibility = _isNewVersionDetected ? Visibility.Visible : Visibility.Collapsed;
            if (_latestInstaller != null)
                NewVersionText.Text = $"V {_latestInstaller.Version}";
        }
        else if (_isNewVersionDetected)
        {
            // 检测到新版本但尚未下载
            CheckUpdateButton.IsEnabled = true;
            UpdateButtonText("Settings.UpdateNow");
            UpdateProgress(100, false);
            NewVersionPanel.Visibility = Visibility.Visible;
            if (_latestInstaller != null)
                NewVersionText.Text = $"V {_latestInstaller.Version}";
        }
        // 其他情况保持初始状态即可
    }

    private void UpdateFirmwareLastCheckTimeDisplay()
    {
        if (FirmwareLastCheckTimeText != null)
        {
            if (_firmwareLastCheckTime.HasValue)
            {
                FirmwareLastCheckTimeText.Text = _firmwareLastCheckTime.Value.ToString("yyyy-MM-dd HH:mm");
            }
            else
            {
                FirmwareLastCheckTimeText.Text = LocalizationService.Instance["Settings.NotChecked"];
            }
        }
    }

    private void InitializeUpdateButton()
    {
        _isNewVersionDetected = false;
        _isUpdating = false;
        _updateProgress = 0;
    }

    private void SetupKeyboardNavigation()
    {
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Once);
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.Continue);
    }

    // ════════════════════════════════════════════════════════════════
    // 系统设置管理（开机启动、语言、版本号等）
    // ════════════════════════════════════════════════════════════════

    /// <summary>加载设置页期间置 true，阻止复选框初始化赋值触发注册表写回</summary>
    private bool _loadingSettings;

    /// <summary>从用户配置中加载系统设置：开机自启、最小化行为、当前语言、软件版本号。</summary>
    private void LoadSettings()
    {
        try
        {
            // 开机自启以注册表实际状态为准（安装向导/用户可能已启用），
            // 不能用 Settings.Default 默认值直接赋 IsChecked：复选框赋值会触发 Changed，
            // 默认 false 会把 HKCU Run 里的自启动项误删。加载期间用守卫阻止写回。
            _loadingSettings = true;
            AutoStartCheckBox.IsChecked = GetAutoStartSetting();
            _loadingSettings = false;

            StartMinimizedCheckBox.IsChecked = Properties.Settings.Default.StartMinimizedToTray;
            CloseMinimizedCheckBox.IsChecked = Properties.Settings.Default.CloseMinimizedToTray;

            var language = GetLanguageSetting();
            foreach (ComboBoxItem item in LanguageComboBox.Items)
            {
                if (item.Tag?.ToString() == language)
                {
                    LanguageComboBox.SelectedItem = item;
                    break;
                }
            }

            var version = GetAssemblyVersion();
            CurrentVersionText.Text = version;
        }
        catch (Exception)
        {
        }
    }

    private bool GetAutoStartSetting()
    {
        // 自启动统一由登录计划任务(HITAPEX_Autostart, RL HIGHEST)承载，仅据此判断
        try
        {
            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", "/Query /TN HITAPEX_Autostart")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            });
            if (p != null)
            {
                p.WaitForExit(8000);
                return p.ExitCode == 0;
            }
        }
        catch
        {
        }
        return false;
    }

    private void SetAutoStartSetting(bool enable)
    {
        // 自启动统一走登录计划任务（RL HIGHEST 免UAC提权启动 requireAdministrator 主程序）；
        // 创建任务需管理员上下文（应用以管理员运行，满足）；不再使用 HKCU Run
        var appPath = Environment.ProcessPath;
        if (enable)
            TryToggleScheduledTask(appPath, enable: true);
        else
            TryToggleScheduledTask(null, enable: false);
    }

    /// <summary>登录计划任务开关（与安装器一致：/RL HIGHEST 免 UAC 提权启动；创建需提权，失败静默）</summary>
    private static void TryToggleScheduledTask(string? appPath, bool enable)
    {
        try
        {
            const string taskName = "HITAPEX_Autostart";
            string args;
            if (enable && appPath != null)
                args = $"/Create /F /TN {taskName} /SC ONLOGON /TR \"\\\"{appPath}\\\"\" /RL HIGHEST";
            else
                args = $"/Delete /TN {taskName} /F";

            using var p = Process.Start(new ProcessStartInfo("schtasks.exe", args)
            {
                UseShellExecute = false,
                CreateNoWindow = true
            });
            p?.WaitForExit(8000);
        }
        catch
        {
            // 忽略：任务创建/删除失败不影响 Run 自启动
        }
    }

    private string GetLanguageSetting()
    {
        return Properties.Settings.Default.Language ?? "zh-CN";
    }

    private void SetLanguageSetting(string language)
    {
        Properties.Settings.Default.Language = language;
        Properties.Settings.Default.Save();
    }

    private string GetAssemblyVersion()
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version;
        return version != null ? $"V {version.Major}.{version.Minor}.{version.Build}" : "V 1.0.0";
    }

    private void UpdateLastCheckTimeDisplay()
    {
        if (_lastCheckUpdateTime.HasValue)
        {
            LastCheckTimeText.Text = _lastCheckUpdateTime.Value.ToString("yyyy-MM-dd HH:mm");
        }
        else
        {
            LastCheckTimeText.Text = LocalizationService.Instance["Settings.NotChecked"];
        }
    }

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton radio && radio.Tag != null)
        {
            var tabName = radio.Tag.ToString();
            SwitchTab(tabName);
        }
    }

    /// <summary>
    /// 切换设置选项卡（系统设置 / 固件更新），使用淡入动画过渡。
    /// 首次切换到固件更新选项卡时自动触发固件版本检查。
    /// </summary>
    private async void SwitchTab(string? tabName)
    {
        if (SystemSettingsContent == null || FirmwareUpdateContent == null)
            return;

        // 切换选项卡时退出用户名编辑态，避免未保存的编辑界面残留到下次进入
        if (UsernameEditBox.Visibility == Visibility.Visible)
            ExitUsernameEditMode();

        var fadeIn = Resources["FadeInStoryboard"] as Storyboard;

        SystemSettingsContent.Visibility = Visibility.Collapsed;
        FirmwareUpdateContent.Visibility = Visibility.Collapsed;
        AccountSettingsContent.Visibility = Visibility.Collapsed;

        Grid? targetContent = tabName switch
        {
            "SystemSettings" => SystemSettingsContent,
            "FirmwareUpdate" => FirmwareUpdateContent,
            "AccountSettings" => AccountSettingsContent,
            _ => SystemSettingsContent
        };

        if (targetContent != null)
        {
            targetContent.Visibility = Visibility.Visible;
            targetContent.Opacity = 0;
            fadeIn?.Begin(targetContent);
        }

        // 首次切换到固件更新选项卡时自动检查固件版本
        if (tabName == "FirmwareUpdate" && !_hasCheckedFirmware)
        {
            _hasCheckedFirmware = true;
            await Task.Delay(300); // 等待选项卡切换动画完成
            await CheckFirmwareUpdatesAsync();
        }
    }

    /// <summary>
    /// 头像按钮点击：打开文件对话框允许用户从本地选择图片替换头像。
    /// </summary>
    private async void AvatarButton_Click(object sender, RoutedEventArgs e)
    {
        var openFileDialog = new OpenFileDialog
        {
            Title = LocalizationService.Instance["Settings.SelectAvatar"],
            Filter = "Image Files (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp|All Files (*.*)|*.*"
        };

        if (openFileDialog.ShowDialog() != true) return;

        // 先预览
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(openFileDialog.FileName);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.EndInit();
            bitmap.Freeze();
            AvatarButton.Content = bitmap;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[SettingsUI] 加载头像预览失败: {ex.Message}");
        }

        // 上传到服务器
        if (App.UserApi?.IsLoggedIn == true)
        {
            var result = await App.UserApi.UploadAvatarAsync(openFileDialog.FileName);
            if (result.IsSuccess)
            {
                Debug.WriteLine("[SettingsUI] 头像上传成功");
                // 更新本地缓存的用户信息，并通知主窗口等订阅者刷新（左下角头像同步）
                if (result.Data != null)
                {
                    App.UserApi.CurrentUser = result.Data;
                    App.UserApi.NotifyUserInfoChanged();
                }
            }
            else
            {
                Debug.WriteLine($"[SettingsUI] 头像上传失败: {result.ErrorMessage}");
            }
        }
    }

    /// <summary>
    /// 显示修改成功 / 失败的 Toast（仿 PedalParameterControl 的 ShowSuccessToast）：
    /// 成功用绿色对勾图标，失败用红色感叹号图标，1 秒后自动消失。
    /// </summary>
    private void ShowResultToast(bool success, string message)
    {
        // 与设备参数页一致：挂到窗口根面板，Toast 浮在整个窗口正中央
        var rootPanel = Window.GetWindow(this)?.Content as Panel;
        if (rootPanel == null) return;

        var toast = new Grid
        {
            Width = 360,
            Height = 100,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        Panel.SetZIndex(toast, 2000);

        // 背景形状
        toast.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M360 0H9L0 9V100H351L360 91V0Z"),
            Fill = new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x4A)),
            Stretch = Stretch.Fill
        });

        // SVG 装饰图形
        toast.Children.Add(new SvgViewbox
        {
            Source = new Uri("/Assets/Group126548867.svg", UriKind.Relative),
            Stretch = Stretch.Fill
        });

        // 边框
        toast.Children.Add(new System.Windows.Shapes.Path
        {
            Width = 340,
            Height = 80,
            Data = Geometry.Parse("M339.5 0.5V73.793L333.793 79.5H0.5V6.20703L6.20703 0.5H339.5Z"),
            Stroke = new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE)),
            StrokeThickness = 1,
            Stretch = Stretch.Fill
        });

        // 内容：图标 + 文字
        var contentPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        var iconCanvas = new Canvas { Width = 22, Height = 22 };
        if (success)
        {
            // 绿色对勾
            var green = new SolidColorBrush(Color.FromRgb(0x16, 0xC6, 0x42));
            iconCanvas.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M6.13672 12.2886L9.29057 14.8117C9.37527 14.8814 9.47445 14.9314 9.5809 14.9581C9.68735 14.9847 9.79839 14.9872 9.90595 14.9655C10.0145 14.9452 10.1175 14.9016 10.2077 14.8379C10.298 14.7742 10.3735 14.6918 10.429 14.5963L15.3675 6.13477"),
                Stroke = green, StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
            });
            iconCanvas.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M10.75 20.75C16.2728 20.75 20.75 16.2728 20.75 10.75C20.75 5.22715 16.2728 0.75 10.75 0.75C5.22715 0.75 0.75 5.22715 0.75 10.75C0.75 16.2728 5.22715 20.75 10.75 20.75Z"),
                Stroke = green, StrokeThickness = 1.5,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
            });
        }
        else
        {
            // 红色感叹号
            var red = new SolidColorBrush(Color.FromRgb(0xC6, 0x0E, 0x0E));
            iconCanvas.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M11 21C16.5228 21 21 16.5228 21 11C21 5.47715 16.5228 1 11 1C5.47715 1 1 5.47715 1 11C1 16.5228 5.47715 21 11 21Z"),
                Stroke = red, StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
            });
            iconCanvas.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M11.0508 5.66602V11.0506"),
                Stroke = red, StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round
            });
            iconCanvas.Children.Add(new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M11.0496 15.9234C11.6443 15.9234 12.1265 15.4412 12.1265 14.8465C12.1265 14.2517 11.6443 13.7695 11.0496 13.7695C10.4548 13.7695 9.97266 14.2517 9.97266 14.8465C9.97266 15.4412 10.4548 15.9234 11.0496 15.9234Z"),
                Fill = red
            });
        }

        var iconViewbox = new Viewbox { Width = 22, Height = 22, Margin = new Thickness(0, 0, 20, 0), Child = iconCanvas };
        contentPanel.Children.Add(iconViewbox);

        contentPanel.Children.Add(new TextBlock
        {
            Text = message,
            FontSize = 30,
            Foreground = new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE)),
            FontWeight = FontWeights.Bold,
            VerticalAlignment = VerticalAlignment.Center
        });

        toast.Children.Add(contentPanel);
        rootPanel.Children.Add(toast);

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (rootPanel.Children.Contains(toast))
                rootPanel.Children.Remove(toast);
        };
        timer.Start();
    }

    /// <summary>点击"立即登录"按钮，弹出登录对话框。</summary>
    private void LoginNowButton_Click(object sender, RoutedEventArgs e)
    {
        var parentWindow = Window.GetWindow(this);
        if (parentWindow is MainWindow mainWindow) mainWindow.LoginPopupDialog.Show();
    }

    /// <summary>点击「修改密码」卡片：打开弹窗并显示修改密码表单。</summary>
    private void ChangePasswordCard_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow mainWindow)
            mainWindow.LoginPopupDialog.ShowChangePassword();
    }

    /// <summary>点击「邮箱换绑」卡片：打开弹窗并显示邮箱换绑表单。</summary>
    private void RebindEmailCard_MouseLeftButtonUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow mainWindow)
            mainWindow.LoginPopupDialog.ShowRebindEmail();
    }

    /// <summary>点击「退出登录」：先弹确认框，确认后再执行退出。</summary>
    private void ConfirmLogout_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is not MainWindow mainWindow)
        {
            PerformLogout();
            return;
        }

        var dialog = mainWindow.GlobalDialog;
        dialog.Title = LocalizationService.Instance["Settings.LogoutTitle"];
        dialog.ShowIcon = false;
        dialog.ShowCloseButton = false;
        dialog.ClearButtons();
        dialog.DialogContent = new TextBlock
        {
            Text = LocalizationService.Instance["Settings.LogoutConfirmMessage"],
            FontSize = 22,
            Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xEE, 0xEE, 0xEE)),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        dialog.AddButton(LocalizationService.Instance["Common.Confirm"], (_, _) =>
        {
            dialog.Hide();
            PerformLogout();
        }, isPrimary: true);
        dialog.AddButton(LocalizationService.Instance["Common.Cancel"], (_, _) => dialog.Hide(), isPrimary: false);
        dialog.Show();
    }

    /// <summary>执行退出登录：清除登录态，刷新界面并提示。</summary>
    private void PerformLogout()
    {
        App.UserApi?.Logout();
        RefreshLoginState();
        ShowResultToast(true, LocalizationService.Instance["Settings.LoggedOut"]);
    }

    // ════════════════════════════════════════════════════════════════
    // 用户名行内编辑
    // ════════════════════════════════════════════════════════════════

    /// <summary>用户名格式：2-20 个字符，只允许中文、字母、数字、下划线和连字符（与后端校验一致）</summary>
    private static readonly System.Text.RegularExpressions.Regex s_usernameRegex =
        new(@"^[\u4e00-\u9fa5A-Za-z0-9_-]{2,20}$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>点击「修改」：未编辑时进入编辑态；编辑态下作为「保存」提交。</summary>
    private void EditUsernameButton_Click(object sender, RoutedEventArgs e)
    {
        if (UsernameEditBox.Visibility == Visibility.Visible)
            _ = SaveUsernameAsync();
        else
            EnterUsernameEditMode();
    }

    /// <summary>进入用户名编辑态：隐藏文本、显示输入框并选中当前值。</summary>
    private void EnterUsernameEditMode()
    {
        if (App.UserApi?.IsLoggedIn != true) return;

        UsernameEditBox.Text = App.UserApi.CurrentUser?.Username ?? UsernameText.Text;
        UsernameText.Visibility = Visibility.Collapsed;
        UsernameEditBox.Visibility = Visibility.Visible;
        EditUsernameButton.Content = LocalizationService.Instance["Common.Save"];

        UsernameEditBox.Focus();
        UsernameEditBox.SelectAll();
    }

    /// <summary>退出用户名编辑态（取消或保存完成后调用）。</summary>
    private void ExitUsernameEditMode()
    {
        UsernameEditBox.Visibility = Visibility.Collapsed;
        UsernameText.Visibility = Visibility.Visible;
        EditUsernameButton.Content = LocalizationService.Instance["Settings.Modify"];
    }

    /// <summary>编辑框按 Enter 保存、按 Esc 取消。</summary>
    private void UsernameEditBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            _ = SaveUsernameAsync();
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            ExitUsernameEditMode();
        }
    }

    /// <summary>
    /// 保存用户名：本地按后端规则校验后调用 PUT /api/auth/update-me。
    /// 成功后更新本地用户缓存并通知订阅者刷新（左下角名称等）。
    /// </summary>
    private async Task SaveUsernameAsync()
    {
        if (App.UserApi?.IsLoggedIn != true) return;

        var name = UsernameEditBox.Text.Trim();

        if (name.Length < 2 || name.Length > 20)
        {
            ShowResultToast(false, LocalizationService.Instance["Login.InvalidUsernameLength"]);
            UsernameEditBox.Focus();
            return;
        }
        if (!s_usernameRegex.IsMatch(name))
        {
            ShowResultToast(false, LocalizationService.Instance["Login.InvalidUsernameFormat"]);
            UsernameEditBox.Focus();
            return;
        }
        // 用户名未改动 → 直接退出编辑态
        if (name == App.UserApi.CurrentUser?.Username)
        {
            ExitUsernameEditMode();
            return;
        }

        EditUsernameButton.IsEnabled = false;
        try
        {
            var result = await App.UserApi.UpdateUserAsync(name);
            if (result.IsSuccess && result.Data != null)
            {
                App.UserApi.CurrentUser = result.Data;
                UsernameText.Text = result.Data.Username;
                ExitUsernameEditMode();
                App.UserApi.NotifyUserInfoChanged();
                ShowResultToast(true, LocalizationService.Instance["Settings.UsernameUpdated"]);
            }
            else
            {
                // Toast 只显示固定四字"修改失败"，服务端错误详情仅记录日志
                Debug.WriteLine($"[SettingsUI] 用户名修改失败: {result.ErrorMessage}");
                ShowResultToast(false, LocalizationService.Instance["Settings.UsernameUpdateFailed"]);
            }
        }
        finally
        {
            EditUsernameButton.IsEnabled = true;
        }
    }

    /// <summary>刷新登录/未登录 UI 显示状态（供外部调用，如登录成功后触发刷新）。</summary>
    public void RefreshLoginState()
    {
        var isLoggedIn = App.UserApi?.IsLoggedIn == true;
        var user = App.UserApi?.CurrentUser;
        Debug.WriteLine($"[SettingsUI] RefreshLoginState: isLoggedIn={isLoggedIn}, CurrentUser={user?.Username}({user?.Email}), UserAccessToken长度={Properties.Settings.Default.UserAccessToken?.Length ?? 0}");
        // 未登录：居中引导内容；已登录：头像 + 个人资料/安全设置两列结构
        NotLoggedInContent.Visibility = isLoggedIn ? Visibility.Collapsed : Visibility.Visible;
        LoggedInLeftPanel.Visibility = isLoggedIn ? Visibility.Visible : Visibility.Collapsed;
        LoggedInRightPanel.Visibility = isLoggedIn ? Visibility.Visible : Visibility.Collapsed;

        // 登录态失效时结束可能残留的用户名编辑态
        if (!isLoggedIn && UsernameEditBox.Visibility == Visibility.Visible)
            ExitUsernameEditMode();
        if (isLoggedIn && user != null)
        {
            // 唯一标识对外展示用 uid（8 位数字字符串）；旧响应无 uid 时回退到数字 id
            var displayId = string.IsNullOrEmpty(user.Uid) ? user.Id.ToString() : user.Uid;
            UsernameText.Text = user.Username;
            UserIdText.Text = displayId;
            EmailText.Text = user.Email;
            LeftUsernameText.Text = user.Username;
            LeftUserIdText.Text = displayId;
            LeftJoinedAtText.Text = FormatJoinMonth(user.CreatedAt);
            LoadAvatarFromServer(user);
            Debug.WriteLine($"[SettingsUI] 已填充用户名={UsernameText.Text}, 邮箱={EmailText.Text}");
        }
    }

    /// <summary>把 ISO 8601 注册时间格式化为「年.月」（本地时区，只精确到月）。</summary>
    private static string FormatJoinMonth(string? createdAt)
    {
        if (string.IsNullOrWhiteSpace(createdAt)) return string.Empty;
        if (DateTimeOffset.TryParse(createdAt, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var created))
        {
            var local = created.ToLocalTime();
            return $"{local.Year}.{local.Month}";
        }
        return string.Empty;
    }

    /// <summary>从服务器加载当前用户头像到头像按钮（头像 URL 为相对路径，需拼接 API 基础地址）</summary>
    private void LoadAvatarFromServer(UserInfo user)
    {
        var url = user.Image?.Url;
        if (string.IsNullOrEmpty(url))
        {
            AvatarButton.Content = null;
            return;
        }
        try
        {
            var fullUrl = UserApiService.BaseUrl + url;
            var bitmap = new BitmapImage(new Uri(fullUrl));
            bitmap.DecodeFailed += (_, _) => Debug.WriteLine($"[SettingsUI] 头像解码失败: {fullUrl}");
            AvatarButton.Content = bitmap;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[SettingsUI] 加载头像失败: {ex.Message}");
        }
    }

    private void AutoStartCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        // 加载设置页期间的赋值仅用于初始化 UI 状态，不写注册表（避免误删安装向导已写入的项）
        if (_loadingSettings)
        {
            Properties.Settings.Default.AutoStart = AutoStartCheckBox.IsChecked == true;
            return;
        }

        if (AutoStartCheckBox.IsChecked == true)
        {
            SetAutoStartSetting(true);
            Properties.Settings.Default.AutoStart = true;
        }
        else
        {
            SetAutoStartSetting(false);
            Properties.Settings.Default.AutoStart = false;
        }
        Properties.Settings.Default.Save();
    }

    private void StartMinimizedCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        Properties.Settings.Default.StartMinimizedToTray = StartMinimizedCheckBox.IsChecked == true;
        Properties.Settings.Default.Save();
    }

    private void CloseMinimizedCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        Properties.Settings.Default.CloseMinimizedToTray = CloseMinimizedCheckBox.IsChecked == true;
        Properties.Settings.Default.Save();
    }

    private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LanguageComboBox.SelectedItem is ComboBoxItem item && item.Tag != null)
        {
            var newLanguage = item.Tag.ToString() ?? "zh-CN";
            var currentLanguage = LocalizationService.Instance.CurrentLanguage;

            if (newLanguage != currentLanguage)
            {
                // 即时切换语言，无需重启
                LocalizationService.Instance.SetLanguage(newLanguage);
            }
        }
    }

    private bool _isDownloaded;
    private bool _firstLoaded = true;
    private bool _keepProgressHidden;

    // ════════════════════════════════════════════════════════════════
    // 软件版本更新（检查更新 → 下载 → 安装）
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 软件更新按钮点击处理（两阶段流程）：
    ///   阶段一：检查是否有新版本。调用 API 获取最新安装包信息，与当前版本比较。
    ///     有更新则显示版本号和"立即更新"按钮；已最新则短暂提示后恢复初始状态。
    ///   阶段二：下载并安装。下载安装包并显示百分比进度，下载完成后自动启动安装程序。
    ///     若自动安装失败，按钮变为"点击安装"供用户手动执行。
    /// 已下载状态下再次点击则直接启动已下载的安装程序。
    /// </summary>
    private async void CheckUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        if (_isUpdating) return;

        if (!_isNewVersionDetected)
        {
            // 阶段一：检查更新
            CheckUpdateButton.IsEnabled = false;
            UpdateButtonText("Settings.Checking");

            try
            {
                _updateCts?.Cancel();
                _updateCts = new CancellationTokenSource();
                var ct = _updateCts.Token;

                // 查询推荐版本：按 is_recommended 过滤，保持默认分页并以 total 判断数量
                InstallerQueryResult query = App.ClientInstallerApi != null
                    ? await App.ClientInstallerApi.GetRecommendedInstallerAsync(ct)
                    : new InstallerQueryResult
                    {
                        Status = InstallerQueryStatus.NetworkError,
                        ErrorMessage = "客户端安装包服务不可用"
                    };

                _lastCheckUpdateTime = DateTime.Now;
                UpdateLastCheckTimeDisplay();

                var recommended = query.IsSuccess ? query.Installer : null;
                _latestInstaller = recommended;

                if (recommended != null && !string.IsNullOrEmpty(recommended.Version))
                {
                    var currentVersion = Assembly.GetExecutingAssembly().GetName().Version;
                    var latestVersion = recommended.ParsedVersion;

                    if (latestVersion > (currentVersion ?? new Version(0, 0, 0, 0)))
                    {
                        // 有新版本
                        NewVersionPanel.Visibility = Visibility.Visible;
                        NewVersionText.Text = $"V {recommended.Version}";
                        _isNewVersionDetected = true;
                        UpdateButtonText("Settings.UpdateNow");

                        // 阶段一结束，确保按钮呈现完整红色（瞬间拉满）
                        UpdateProgress(100, false);
                        CheckUpdateButton.IsEnabled = true;
                    }
                    else
                    {
                        // 已是最新版本，隐藏红色进度条，按钮不可点击，3秒后恢复
                        _keepProgressHidden = true;
                        UpdateButtonText("Settings.AlreadyLatest");
                        UpdateProgress(0, false);
                        await Task.Delay(3000, ct);
                        _keepProgressHidden = false;
                        UpdateButtonText("Settings.CheckUpdate");
                        UpdateProgress(100, false);
                        CheckUpdateButton.IsEnabled = true;
                    }
                }
                else
                {
                    // 没有推荐、查询失败或推荐配置异常：结束本次检查，
                    // 不能据此认定"已是最新版本"，仅恢复按钮状态
                    if (!query.IsSuccess)
                        Debug.WriteLine($"[SettingsUI] 检查更新未获得推荐版本: {query.Status} {query.ErrorMessage}");

                    UpdateButtonText("Settings.CheckUpdate");
                    UpdateProgress(0, false);
                    CheckUpdateButton.IsEnabled = true;
                }
            }
            catch (OperationCanceledException)
            {
                UpdateButtonText("Settings.CheckUpdate");
                UpdateProgress(0, false);
                CheckUpdateButton.IsEnabled = true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SettingsUI] 检查更新异常: {ex.Message}");
                UpdateButtonText("Settings.CheckUpdate");
                UpdateProgress(0, false);
                CheckUpdateButton.IsEnabled = true;
            }
        }
        else if (_isDownloaded && !string.IsNullOrEmpty(_installerPath))
        {
            // 已下载未装完（上次失败/取消）：重新尝试启动静默更新
            _ = RetryLaunchUpdaterAsync(_installerPath);
        }
        else
        {
            // 阶段二：下载（按钮内进度条）→ 退出主程序，由静默更新器完成替换并拉起新版本
            if (_latestInstaller?.Installer == null) return;

            // 便携版/开发目录无法走静默更新，提前拦截避免下载后程序直接退出
            if (!EnsureRunningFromInstalledDir())
            {
                UpdateButtonText("Settings.UpdateNow");
                UpdateProgress(0, false);
                return;
            }

            _isUpdating = true;
            CheckUpdateButton.IsEnabled = false;
            _updateProgress = 0;
            UpdateProgress(0, false);

            _updateCts?.Cancel();
            _updateCts = new CancellationTokenSource();
            var ct = _updateCts.Token;

            try
            {
                var progress = new Progress<int>(percent =>
                {
                    _updateProgress = percent;
                    UpdateProgress(percent, true);
                    UpdateButtonTextRaw($"{percent}%");
                });

                // 下载并校验 SHA-256，校验不通过视为不可安装
                InstallerDownloadResult download = App.ClientInstallerApi != null
                    ? await App.ClientInstallerApi.DownloadInstallerAsync(
                        _latestInstaller.Installer.Url, _latestInstaller.Installer.Sha256, progress, ct)
                    : new InstallerDownloadResult { ErrorMessage = "客户端安装包服务不可用" };

                var path = download.FilePath;

                if (!download.IsSuccess || string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    Debug.WriteLine($"[SettingsUI] 安装包下载失败: {download.ErrorMessage}");

                    // 下载失败，恢复按钮状态以便重试
                    UpdateButtonText("Settings.UpdateNow");
                    UpdateProgress(0, false);
                    _isUpdating = false;
                    CheckUpdateButton.IsEnabled = true;

                    if (download.HashMismatch)
                        ShowResultToast(false, LocalizationService.Instance["Settings.InstallerVerifyFailed"]);

                    return;
                }

                _installerPath = path;
                UpdateProgress(100, true);

                // 启动静默更新器；确认其已运行后主程序退出，安装器完成替换后会自动拉起新版本
                var launch = await Task.Run(() => TryLaunchUpdater(path, ct), ct);
                if (launch != UpdaterLaunchResult.Started)
                {
                    // 保留已下载状态供手动重试
                    UpdateButtonText("Settings.InstallNow");
                    UpdateProgress(100, false);
                    _isDownloaded = true;
                    _isUpdating = false;
                    CheckUpdateButton.IsEnabled = true;

                    if (launch == UpdaterLaunchResult.Failed)
                        ShowUpdateLaunchFailed();
                    else
                        ShowUpdateCancelled();

                    return;
                }

                _isUpdating = false;
                Application.Current.Shutdown();
                return;
            }
            catch (OperationCanceledException)
            {
                UpdateButtonText("Settings.UpdateNow");
                UpdateProgress(0, false);
                _isUpdating = false;
                CheckUpdateButton.IsEnabled = true;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SettingsUI] 更新异常: {ex.Message}");
                UpdateButtonText("Settings.UpdateNow");
                UpdateProgress(0, false);
                _isUpdating = false;
                CheckUpdateButton.IsEnabled = true;
            }
        }
    }

    /// <summary>
    /// 已下载未装完的手动重试：再次尝试启动静默更新器（不重复下载）。
    /// </summary>
    private async Task RetryLaunchUpdaterAsync(string installerPath)
    {
        if (_isUpdating) return;

        // 已下载后目录可能被移动/拷贝，启动前再次校验安装目录
        if (!EnsureRunningFromInstalledDir())
        {
            UpdateButtonText("Settings.InstallNow");
            UpdateProgress(100, false);
            return;
        }

        _isUpdating = true;
        CheckUpdateButton.IsEnabled = false;

        _updateCts?.Cancel();
        _updateCts = new CancellationTokenSource();
        var ct = _updateCts.Token;

        try
        {
            var launch = await Task.Run(() => TryLaunchUpdater(installerPath, ct), ct);
            if (launch != UpdaterLaunchResult.Started)
            {
                UpdateButtonText("Settings.InstallNow");
                UpdateProgress(100, false);
                _isDownloaded = true;
                _isUpdating = false;
                CheckUpdateButton.IsEnabled = true;

                if (launch == UpdaterLaunchResult.Failed)
                    ShowUpdateLaunchFailed();
                else
                    ShowUpdateCancelled();

                return;
            }

            _isUpdating = false;
            Application.Current.Shutdown();
        }
        catch (OperationCanceledException)
        {
            UpdateButtonText("Settings.UpdateNow");
            UpdateProgress(0, false);
            _isUpdating = false;
            CheckUpdateButton.IsEnabled = true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[SettingsUI] 更新异常: {ex.Message}");
            UpdateButtonText("Settings.UpdateNow");
            UpdateProgress(0, false);
            _isUpdating = false;
            CheckUpdateButton.IsEnabled = true;
        }
    }

    /// <summary>安装器启动结果。</summary>
    private enum UpdaterLaunchResult
    {
        /// <summary>安装器已启动，主程序可以退出</summary>
        Started,
        /// <summary>用户取消 UAC 或被系统阻止，安装器未运行</summary>
        Cancelled,
        /// <summary>安装器启动后立即退出（退出码非 0），通常为安装失败</summary>
        Failed
    }

    /// <summary>
    /// 启动静默更新器（/update + 当前进程 PID，ShellExecute 触发 UAC 提权），等待其真正开始执行。
    /// 传 PID 是为了让安装器在备份前等待旧进程完全退出，避免文件占用导致升级失败。
    /// </summary>
    private static UpdaterLaunchResult TryLaunchUpdater(string installerPath, CancellationToken ct)
    {
        Process? proc;
        try
        {
            proc = Process.Start(new ProcessStartInfo
            {
                FileName = installerPath,
                Arguments = $"/update {Environment.ProcessId}",
                // 不能继承主程序位于安装目录的工作目录，否则安装器无法重命名该目录
                WorkingDirectory = System.IO.Path.GetDirectoryName(installerPath)
                                   ?? System.IO.Path.GetTempPath(),
                UseShellExecute = true
            });
        }
        catch (Win32Exception)
        {
            return UpdaterLaunchResult.Cancelled; // 用户取消 UAC 等
        }

        if (proc == null)
            return UpdaterLaunchResult.Failed;

        // 短暂观察即可：安装器要先等本进程退出才会有进度输出，
        // 这里不能等进度文件，否则双方互等会拖到超时，出现“两个窗口同时存在”。
        var deadline = Environment.TickCount64 + 1200;
        while (Environment.TickCount64 < deadline && !proc.HasExited)
        {
            if (ct.IsCancellationRequested) return UpdaterLaunchResult.Cancelled;
            Thread.Sleep(100);
        }

        if (!proc.HasExited)
            return UpdaterLaunchResult.Started; // 进程仍在 → 视为启动成功

        // 安装器在观察窗口内就退出：退出码 0 视为已完成，其余视为启动失败
        try
        {
            return proc.ExitCode == 0 ? UpdaterLaunchResult.Started : UpdaterLaunchResult.Failed;
        }
        catch (InvalidOperationException)
        {
            return UpdaterLaunchResult.Failed;
        }
    }

    /// <summary>
    /// 在线更新前置校验：必须从安装器登记的安装目录运行。
    /// 便携版或开发目录运行时静默更新会直接中止且不拉起程序，因此提前拦截并提示。
    /// </summary>
    private bool EnsureRunningFromInstalledDir()
    {
        var registered = ReadRegisteredInstallDir();
        var current = AppContext.BaseDirectory;

        var matches = false;
        if (!string.IsNullOrWhiteSpace(registered))
        {
            try
            {
                matches = string.Equals(
                    NormalizeDir(registered), NormalizeDir(current), StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception)
            {
                matches = false;
            }
        }

        if (matches) return true;

        Debug.WriteLine($"[SettingsUI] 非安装目录运行，跳过在线更新: 运行目录={current}, 注册表={registered ?? "(无)"}");
        ShowResultToast(false, LocalizationService.Instance["Settings.UpdateRequiresInstall"]);
        return false;
    }

    private static string NormalizeDir(string dir) =>
        System.IO.Path.GetFullPath(dir)
            .TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);

    /// <summary>读取安装器写入的安装目录（HKLM 卸载项 InstallLocation）。</summary>
    private static string? ReadRegisteredInstallDir()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\HITAPEX");
            return key?.GetValue("InstallLocation") as string;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>用户取消 UAC 时的提示。</summary>
    private static void ShowUpdateCancelled()
    {
        var title = LocalizationService.Instance["Settings.Prompt"];
        var message = LocalizationService.Instance["Settings.Update.Cancelled"];
        MessageBox.Show(
            Application.Current?.MainWindow is { } owner ? owner : null,
            message, title, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    /// <summary>安装器启动后立即失败时的提示（含日志路径）。</summary>
    private static void ShowUpdateLaunchFailed()
    {
        var title = LocalizationService.Instance["Settings.Prompt"];
        var logPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hxp_update_setup.log");
        var message = string.Format(
            LocalizationService.Instance["Settings.Update.LaunchFailed"], logPath);
        MessageBox.Show(
            Application.Current?.MainWindow is { } owner ? owner : null,
            message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    /// <summary>
    /// 查看更新日志按钮点击 —— 弹出 ModalDialog 显示最新版本的更新日志。
    /// </summary>
    private void ViewUpdateLogButton_Click(object sender, RoutedEventArgs e)
    {
        if (_latestInstaller == null || string.IsNullOrEmpty(_latestInstaller.Log)) return;

        var parentWindow = Window.GetWindow(this);
        if (parentWindow is MainWindow mainWindow)
        {
            var dialog = mainWindow.GlobalDialog;
            dialog.Title = LocalizationService.Instance["Settings.UpdateLogTitle"];
            dialog.ShowCloseButton = true;
            dialog.ClearButtons();

            var scrollViewer = new ScrollViewer
            {
                MaxHeight = 200,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Margin = new Thickness(0, 10, 0, 0)
            };

            var logText = new TextBlock
            {
                Text = _latestInstaller.Log,
                Foreground = new SolidColorBrush(Color.FromRgb(255, 255, 255)),
                FontSize = 22,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Left,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                LineHeight = 32,
                Margin = new Thickness(0, 0, 0, 0)
            };

            scrollViewer.Content = logText;
            dialog.DialogContent = scrollViewer;

            dialog.Show();
        }
    }

    // ════════════════════════════════════════════════════════════════
    // UI 辅助方法（按钮文字、进度条、形状重绘等）
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// 通过绑定设置按钮文字，语言切换时自动刷新（适用本地化 key）。
    /// </summary>
    private void UpdateButtonText(string locKey)
    {
        if (CheckUpdateButton.Template?.FindName("ButtonText", CheckUpdateButton) is TextBlock buttonText)
        {
            buttonText.SetBinding(TextBlock.TextProperty, new Binding
            {
                Source = LocalizationService.Instance,
                Path = new PropertyPath($"[{locKey}]"),
                Mode = BindingMode.OneWay
            });
        }
        ScheduleShapeRedraw();
    }

    /// <summary>
    /// 直接设置按钮文字（适用非本地化的动态文本，如百分比 "50%"）。
    /// </summary>
    private void UpdateButtonTextRaw(string text)
    {
        if (CheckUpdateButton.Template?.FindName("ButtonText", CheckUpdateButton) is TextBlock buttonText)
        {
            buttonText.Text = text;
        }
        ScheduleShapeRedraw();
    }

    private void ScheduleShapeRedraw()
    {
        var button = CheckUpdateButton;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (button.Template.FindName("UpdateButtonGrid", button) is Grid grid)
                RedrawUpdateButtonShape(grid);
        }), DispatcherPriority.Loaded);
    }

    private void UpdateProgress(int progress, bool smooth = true)
    {
        var grid = CheckUpdateButton.Template.FindName("UpdateButtonGrid", CheckUpdateButton) as Grid;
        var buttonWidth = grid?.ActualWidth ?? 122;
        double width = buttonWidth * progress / 100.0;
        SetProgressClip(width, smooth);
    }

    private void SetProgressClip(double width, bool smooth = true)
    {
        if (CheckUpdateButton.Template.FindName("ProgressBackground", CheckUpdateButton) is System.Windows.Shapes.Path pg)
        {
            // 右侧切角和按钮形状一致：从 (p,21) 斜切到 (p-6,27)
            pg.Clip = Geometry.Parse($"M-100,0 L{width:F3},0 L{width:F3},21 L{width - 6:F3},27 L-100,27 Z");
        }
    }

    // SettingsUserControl.xaml.cs
    private void SocialMediaButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button button && button.Tag is string platform)
        {
            var url = platform switch
            {
                "douyin" => "https://www.douyin.com/user/chengyou",
                "xiaohongshu" => "https://www.xiaohongshu.com/user/chengyou",
                "weibo" => "https://weibo.com/chengyou",
                "wechat" => "weixin://",
                "bilibili" => "https://space.bilibili.com/chengyou",
                _ => null
            };

            if (!string.IsNullOrEmpty(url))
            {
                try
                {
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = url,
                        UseShellExecute = true
                    });
                }
                catch
                {
                }
            }
        }
    }

    // ════════════════════════════════════════════════════════════════
    // 固件版本检查
    // ════════════════════════════════════════════════════════════════

    private async void FirmwareCheckUpdateButton_Click(object sender, RoutedEventArgs e)
    {
        UpdateFirmwareButtonText("Settings.Checking");
        await CheckFirmwareUpdatesAsync();
    }

    /// <summary>
    /// 设置固件检查更新按钮文字，与软件更新按钮共用 UpdateButtonStyle 模板。
    /// </summary>
    private void UpdateFirmwareButtonText(string locKey)
    {
        if (FirmwareCheckUpdateButton.Template?.FindName("ButtonText", FirmwareCheckUpdateButton) is TextBlock buttonText)
        {
            buttonText.SetBinding(TextBlock.TextProperty, new Binding
            {
                Source = LocalizationService.Instance,
                Path = new PropertyPath($"[{locKey}]"),
                Mode = BindingMode.OneWay
            });
        }
    }

    /// <summary>按设备类型返回固件列表第一列的图标资源。</summary>
    private static Uri GetDeviceIcon(DeviceType type)
    {
        return type switch
        {
            DeviceType.Base => new Uri("/Assets/base-fw.svg", UriKind.Relative),
            DeviceType.Wheel => new Uri("/Assets/steeringwheel-fw.svg", UriKind.Relative),
            DeviceType.Pedal => new Uri("/Assets/pedal-fw.svg", UriKind.Relative),
            _ => new Uri("/Assets/Intersect.svg", UriKind.Relative)
        };
    }

    /// <summary>
    /// 检查所有已连接设备的固件更新：
    ///   1. 对每台设备按 VID/PID 查询推荐固件（结果按 VID/PID 缓存，同型号设备只请求一次）
    ///   2. 读取设备当前固件版本（更新模式下设备不响应普通命令，跳过读取）
    ///   3. 比较版本：基座分别比较主控与蓝牙，面盘/踏板只比较主控
    ///   4. 重建 DeviceList 并绑定到列表控件；无设备时插入占位提示项
    /// </summary>
    private async Task CheckFirmwareUpdatesAsync()
    {
        if (_isFirmwareChecking || _isFirmwareUpdating) return;

        _isFirmwareChecking = true;
        FirmwareCheckUpdateButton.IsEnabled = false;

        try
        {
            Debug.WriteLine("[FirmwareUI] 开始检查固件更新...");

            // Step 1: 清空缓存与列表，按设备重新查询
            _firmwareQueries.Clear();
            DeviceList.Clear();

            var connectedDevices = App.UsbManager?.ConnectedDevices ?? new List<UsbDeviceInfo>().AsReadOnly();
            Debug.WriteLine($"[FirmwareUI] 已连接设备数: {connectedDevices.Count}");

            var disabledBrush = new SolidColorBrush(Color.FromArgb(77, 238, 238, 238));
            var updateGradient = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1)
            };
            updateGradient.GradientStops.Add(new GradientStop(Color.FromRgb(198, 14, 14), 0));
            updateGradient.GradientStops.Add(new GradientStop(Color.FromRgb(96, 7, 7), 1));

            for (int i = 0; i < connectedDevices.Count; i++)
            {
                var usbDevice = connectedDevices[i];
                var deviceIndex = i;

                var deviceType = DeviceRegistry.GetDeviceType(usbDevice.Vid, usbDevice.Pid);
                var descriptor = DeviceRegistry.FindByVidPid(usbDevice.Vid, usbDevice.Pid);
                var isUpdateMode = DeviceRegistry.IsUpdateMode(usbDevice.Vid, usbDevice.Pid);
                var displayName = isUpdateMode
                    ? string.Format(LocalizationService.Instance["Firmware.UpdateModeDevice"], descriptor?.ModelName ?? LocalizationService.Instance["Firmware.UnknownDevice"])
                    : DeviceRegistry.GetDisplayName(usbDevice.Vid, usbDevice.Pid);
                var deviceTypeName = deviceType switch
                {
                    DeviceType.Base => LocalizationService.Instance["Status.DeviceTypeBase"],
                    DeviceType.Pedal => LocalizationService.Instance["Status.DeviceTypePedal"],
                    DeviceType.Wheel => LocalizationService.Instance["Status.DeviceTypeWheel"],
                    _ => LocalizationService.Instance["Firmware.UnknownDevice"]
                };

                // 读取设备当前固件版本；更新模式下设备不响应普通命令，跳过读取
                DeviceInfoResponse? deviceInfo = null;
                if (!isUpdateMode && App.FirmwareUpdater != null)
                {
                    deviceInfo = await App.FirmwareUpdater.GetDeviceInfoAsync(usbDevice, deviceType);
                    if (deviceInfo == null)
                        Debug.WriteLine($"[FirmwareUI] 无法获取设备 {usbDevice.DeviceKey} 的信息");
                }

                // 更新模式设备用正常模式 VID/PID 查询（接口按正常模式 PID 录入）
                var lookupVid = isUpdateMode && descriptor != null ? descriptor.NormalMode.Vid : usbDevice.Vid;
                var lookupPid = isUpdateMode && descriptor != null ? descriptor.NormalMode.Pid : usbDevice.Pid;
                var query = await GetRecommendedCachedAsync(lookupVid, lookupPid);

                var isBase = deviceType == DeviceType.Base;
                var mainFirmware = query.IsSuccess
                    ? (isBase ? query.MainController : FirmwareApiService.SelectSingleComponentFirmware(query.Firmwares))
                    : null;
                var bluetoothFirmware = isBase && query.IsSuccess ? query.Bluetooth : null;

                // 严格校验文件配置：基座主控需 2 个（core1/core2），其余组件需 1 个。
                // 只隐藏配置不合规的那个组件，不影响同一设备的其他组件；
                // 对用户仅表现为"该组件无更新"，原因写入调试日志
                if (mainFirmware != null)
                {
                    string mainError;
                    var mainValid = isBase
                        ? mainFirmware.TryGetMainControllerFiles(out _, out _, out mainError)
                        : mainFirmware.TryGetSingleFile(out _, out mainError);

                    if (!mainValid)
                    {
                        Debug.WriteLine($"[FirmwareUI] {displayName} 主控固件配置异常: {mainError}");
                        mainFirmware = null;
                    }
                }

                if (bluetoothFirmware != null &&
                    !bluetoothFirmware.TryGetSingleFile(out _, out var bluetoothError))
                {
                    Debug.WriteLine($"[FirmwareUI] {displayName} 蓝牙固件配置异常: {bluetoothError}");
                    bluetoothFirmware = null;
                }

                var mainVersion = deviceInfo?.VersionString ?? LocalizationService.Instance["DeviceParam.Unknown"];
                var bluetoothVersion = deviceInfo?.BluetoothVersionString ?? LocalizationService.Instance["DeviceParam.Unknown"];

                var currentVersion = isUpdateMode
                    ? LocalizationService.Instance["Firmware.UpdateMode"]
                    : (isBase ? $"{mainVersion} / {bluetoothVersion}" : mainVersion);

                var hasMainUpdate = mainFirmware != null &&
                                    (isUpdateMode || FirmwareUpdateService.IsNewerVersion(mainVersion, mainFirmware.Version));
                // 更新模式设备不响应设备信息命令，无法刷蓝牙；蓝牙更新仅在正常模式下提供
                var hasBluetoothUpdate = bluetoothFirmware != null && !isUpdateMode &&
                                         (deviceInfo?.IsBluetoothInUpdateMode == true
                                          || FirmwareUpdateService.IsNewerVersion(bluetoothVersion, bluetoothFirmware.Version));

                string status;
                Brush buttonBg;
                var updateDesc = "";

                if (hasMainUpdate || hasBluetoothUpdate)
                {
                    if (!isBase && hasMainUpdate && mainFirmware != null)
                    {
                        // 面盘/踏板没有蓝牙芯片，只显示版本号，不加"主控"前缀
                        status = string.Format(LocalizationService.Instance["Firmware.NewVersion"], mainFirmware.Version);
                    }
                    else
                    {
                        // 基座按组件分行显示，避免超出状态列宽（列宽 185px）
                        var parts = new List<string>();
                        if (hasMainUpdate && mainFirmware != null)
                            parts.Add($"{LocalizationService.Instance["Firmware.CompMainController"]} v{mainFirmware.Version}");
                        if (hasBluetoothUpdate && bluetoothFirmware != null)
                            parts.Add($"{LocalizationService.Instance["Firmware.CompBluetooth"]} v{bluetoothFirmware.Version}");

                        status = string.Join("\n", parts.Select(part =>
                            string.Format(LocalizationService.Instance["Firmware.NewVersionComponents"], part)));
                    }

                    buttonBg = updateGradient;

                    var preferChinese = LocalizationService.Instance.CurrentLanguage != "en-US";
                    var logs = new List<string>();
                    if (hasMainUpdate && mainFirmware != null)
                        logs.Add(mainFirmware.GetUpdateLog(preferChinese));
                    if (hasBluetoothUpdate && bluetoothFirmware != null)
                        logs.Add(bluetoothFirmware.GetUpdateLog(preferChinese));
                    updateDesc = string.Join("\n\n", logs.Where(l => !string.IsNullOrWhiteSpace(l)));
                }
                else
                {
                    // 无可用更新：接口无记录、查询失败、文件配置不合规等一律显示"已是最新版本"，
                    // 不向用户暴露接口/配置层面的问题
                    status = LocalizationService.Instance["Firmware.AlreadyLatest"];
                    buttonBg = disabledBrush;
                }

                Debug.WriteLine($"[FirmwareUI] 设备: {displayName}, 当前版本={currentVersion}, 状态={status}, 主控可更新={hasMainUpdate}, 蓝牙可更新={hasBluetoothUpdate}");

                var deviceItem = new DeviceItem
                {
                    DeviceType = deviceTypeName,
                    Model = descriptor?.ModelName ?? displayName,
                    SerialNumber = usbDevice.SerialNumber,
                    CurrentVersion = currentVersion,
                    Status = status,
                    ButtonBackground = buttonBg,
                    UpdateDescription = updateDesc,
                    UsbDevice = usbDevice,
                    FirmwareInfo = mainFirmware,
                    BluetoothFirmwareInfo = bluetoothFirmware,
                    HasMainControllerUpdate = hasMainUpdate,
                    HasBluetoothUpdate = hasBluetoothUpdate,
                    DeviceIndex = deviceIndex,
                    DeviceIcon = GetDeviceIcon(deviceType),
                };

                deviceItem.UpdateCommand = new RelayCommand(_ =>
                {
                    if (hasMainUpdate || hasBluetoothUpdate)
                        ShowUpdateDialog(deviceItem);
                });

                DeviceList.Add(deviceItem);
            }

            // If no devices found, show placeholder
            if (DeviceList.Count == 0)
            {
                DeviceList.Add(new DeviceItem
                {
                    DeviceType = LocalizationService.Instance["Settings.Prompt"],
                    Model = LocalizationService.Instance["Firmware.NoDeviceDetected"],
                    SerialNumber = "-",
                    CurrentVersion = "-",
                    Status = LocalizationService.Instance["Firmware.ConnectDevice"],
                    ButtonBackground = disabledBrush,
                    UpdateCommand = new RelayCommand(_ => { }),
                    DeviceIcon = GetDeviceIcon(DeviceType.Unknown),
                });
            }

            _firmwareLastCheckTime = DateTime.Now;
            UpdateFirmwareLastCheckTimeDisplay();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[FirmwareUI] 检查固件更新异常: {ex.Message}");
        }
        finally
        {
            _isFirmwareChecking = false;
            FirmwareCheckUpdateButton.IsEnabled = true;
            UpdateFirmwareButtonText("Settings.CheckUpdate");
        }
    }

    /// <summary>
    /// 按 VID/PID 查询推荐固件，同一轮检查内复用结果。
    /// </summary>
    private async Task<FirmwareQueryResult> GetRecommendedCachedAsync(int vid, int pid)
    {
        var key = $"{vid:X4}:{pid:X4}";
        if (_firmwareQueries.TryGetValue(key, out var cached))
            return cached;

        var query = App.FirmwareApi != null
            ? await App.FirmwareApi.GetRecommendedAsync(vid, pid)
            : new FirmwareQueryResult
            {
                Status = FirmwareQueryStatus.NetworkError,
                ErrorMessage = "固件服务不可用"
            };

        _firmwareQueries[key] = query;
        return query;
    }

    /// <summary>
    /// 把更新结果格式化为列表"当前版本"列的显示文本。
    /// 基座会同时展示主控与蓝牙两个组件的版本。
    /// </summary>
    private static string FormatUpdatedVersion(DeviceItem device, FirmwareUpdateResult result)
    {
        static string WithPrefix(string version) =>
            version.StartsWith("v", StringComparison.OrdinalIgnoreCase) ? version : $"v{version}";

        var isBase = device.UsbDevice != null &&
                     DeviceRegistry.GetDeviceType(device.UsbDevice.Vid, device.UsbDevice.Pid) == DeviceType.Base;

        if (!isBase)
            return string.IsNullOrWhiteSpace(result.NewVersion) ? device.CurrentVersion : WithPrefix(result.NewVersion);

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(result.NewVersion))
            parts.Add($"{LocalizationService.Instance["Firmware.CompMainController"]} {WithPrefix(result.NewVersion)}");
        if (!string.IsNullOrWhiteSpace(result.NewBluetoothVersion))
            parts.Add($"{LocalizationService.Instance["Firmware.CompBluetooth"]} {WithPrefix(result.NewBluetoothVersion)}");

        return parts.Count > 0 ? string.Join(" / ", parts) : device.CurrentVersion;
    }

    // ════════════════════════════════════════════════════════════════
    // 批量固件更新
    // ════════════════════════════════════════════════════════════════

    /// <summary>供外部调用，切换到固件更新选项卡</summary>
    public void SwitchToFirmwareUpdateTab(List<UsbDeviceInfo>? updateModeDevices = null)
    {
        if (FirmwareUpdateTab != null)
            FirmwareUpdateTab.IsChecked = true;

        if (updateModeDevices != null && updateModeDevices.Count > 0)
        {
            // 延迟确保 tab 切换和 UI 加载完成后再启动批量更新
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                async () => await StartBatchUpdateAsync(updateModeDevices));
        }
    }

    /// <summary>
    /// 批量固件更新流程（通常从异常弹窗跳转而来）：
    ///   1. 按正常模式 VID/PID 查询每台更新模式设备的推荐固件
    ///   2. 组建设备列表（基座同时包含主控与蓝牙固件）
    ///   3. 按顺序对每台设备执行 StartDeviceUpdateInternalAsync（fromBatch=true）
    ///   4. 全部完成后弹出批量更新结果提示，并刷新设备列表
    /// </summary>
    private async Task StartBatchUpdateAsync(List<UsbDeviceInfo> updateModeDevices)
    {
        if (_isFirmwareUpdating) return;
        _isFirmwareUpdating = true;
        _firmwareUpdateCts = new CancellationTokenSource();
        var ct = _firmwareUpdateCts.Token;

        try
        {
            // Step 1: 为每台设备查询推荐固件并构建更新列表
            var updateList = new List<DeviceItem>();
            var missingFirmwareNames = new List<string>();
            foreach (var device in updateModeDevices)
            {
                var descriptor = DeviceRegistry.FindByVidPid(device.Vid, device.Pid);
                var deviceName = descriptor?.ModelName ?? LocalizationService.Instance["Settings.Device"];
                var lookupVid = descriptor?.NormalMode.Vid ?? device.Vid;
                var lookupPid = descriptor?.NormalMode.Pid ?? device.Pid;

                var query = await GetRecommendedCachedAsync(lookupVid, lookupPid);
                var isBase = descriptor?.DeviceType == DeviceType.Base;
                // 批量入口的设备均处于主控更新模式，只能刷主控固件；
                // 基座蓝牙芯片需设备恢复正常模式后单独更新
                var mainFirmware = query.IsSuccess
                    ? (isBase ? query.MainController : FirmwareApiService.SelectSingleComponentFirmware(query.Firmwares))
                    : null;

                // 严格校验文件配置，不合规时跳过该设备
                if (mainFirmware != null)
                {
                    string configError;
                    var configValid = isBase
                        ? mainFirmware.TryGetMainControllerFiles(out _, out _, out configError)
                        : mainFirmware.TryGetSingleFile(out _, out configError);

                    if (!configValid)
                    {
                        Debug.WriteLine($"[FirmwareUI] 批量更新: {deviceName} 固件配置异常: {configError}");
                        mainFirmware = null;
                    }
                }

                if (mainFirmware != null)
                {
                    // 确保进度标题使用设备型号名称而非设备类别
                    if (!string.IsNullOrEmpty(descriptor?.ModelName))
                        mainFirmware.DeviceName = descriptor.ModelName;

                    var status = string.Format(
                        LocalizationService.Instance["Firmware.NewVersionComponents"],
                        $"{LocalizationService.Instance["Firmware.CompMainController"]} v{mainFirmware.Version}");

                    updateList.Add(new DeviceItem
                    {
                        Model = descriptor?.ModelName ?? deviceName,
                        SerialNumber = device.SerialNumber,
                        CurrentVersion = LocalizationService.Instance["Firmware.UpdateMode"],
                        Status = status,
                        UsbDevice = device,
                        FirmwareInfo = mainFirmware,
                        HasMainControllerUpdate = true,
                        ButtonBackground = new SolidColorBrush(Color.FromArgb(77, 238, 238, 238))
                    });
                }
                else
                {
                    missingFirmwareNames.Add(deviceName);
                    Debug.WriteLine($"[FirmwareUI] 批量更新: {deviceName} 无可用推荐固件，跳过");
                }
            }

            if (updateList.Count == 0)
            {
                var names = string.Join("、", missingFirmwareNames);
                ShowBatchResultDialog(string.Format(LocalizationService.Instance["Firmware.NoFirmwareAvailable"], names));
                return;
            }

            // Step 3: 依次更新每台设备，记录更新成功与失败的设备名
            var succeededNames = new List<string>();
            var failedNames = new List<string>();
            for (int i = 0; i < updateList.Count; i++)
            {
                if (ct.IsCancellationRequested) break;

                var item = updateList[i];
                var modelName = item.Model ?? LocalizationService.Instance["Firmware.UnknownDevice"];
                if (updateList.Count > 1)
                    item.Model = $"{modelName} ({i + 1}/{updateList.Count})";

                try
                {
                    await StartDeviceUpdateInternalAsync(item, fromBatch: true);
                    succeededNames.Add(modelName);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[FirmwareUI] 批量更新: {modelName} 异常: {ex.Message}");
                    failedNames.Add(modelName);
                }
            }

            if (!ct.IsCancellationRequested)
            {
                var allNames = string.Join("、", updateList.Select(d => d.FirmwareInfo?.DeviceName ?? d.Model ?? ""));
                if (failedNames.Count == 0)
                    ShowBatchResultDialog(string.Format(LocalizationService.Instance["Firmware.UpdateSuccess"], allNames));
                else
                    ShowBatchResultDialog(string.Format(LocalizationService.Instance["Firmware.UpdatePartial"], allNames, string.Join("、", failedNames)));
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[FirmwareUI] 批量更新异常: {ex.Message}");
            ShowBatchResultDialog(string.Format(LocalizationService.Instance["Firmware.UpdateError"], ex.Message));
        }
        finally
        {
            _isFirmwareUpdating = false;
            _firmwareUpdateCts?.Dispose();
            _firmwareUpdateCts = null;
        }
    }

    /// <summary>
    /// 显示批量更新的结果提示弹窗，按钮居中显示在底部。
    /// </summary>
    private void ShowBatchResultDialog(string message)
    {
        var parentWindow = Window.GetWindow(this);
        if (parentWindow is not MainWindow mainWindow) return;

        Dispatcher.Invoke(() =>
        {
            var dialog = mainWindow.GlobalDialog;
            dialog.Title = LocalizationService.Instance["Firmware.FirmwareUpdate"];
            dialog.ClearButtons();

            var messageBlock = new TextBlock
            {
                Text = message,
                FontSize = 22,
                Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };

            var button = new Button
            {
                Content = LocalizationService.Instance["Common.Confirm"],
                Width = 172,
                Height = 32,
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Center
            };

            var template = new ControlTemplate(typeof(Button));
            var gridFactory = new FrameworkElementFactory(typeof(Grid));
            var pathFactory = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
            pathFactory.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M0 6V32H166L172 26V0H6L0 6Z"));
            pathFactory.SetValue(System.Windows.Shapes.Path.StretchProperty, Stretch.Fill);
            pathFactory.SetValue(System.Windows.Shapes.Path.WidthProperty, 172.0);
            pathFactory.SetValue(System.Windows.Shapes.Path.HeightProperty, 32.0);

            var gradient = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0), EndPoint = new Point(0, 1), Opacity = 0.8
            };
            gradient.GradientStops.Add(new GradientStop(Color.FromRgb(198, 14, 14), 0));
            gradient.GradientStops.Add(new GradientStop(Color.FromRgb(96, 7, 7), 1));
            pathFactory.SetValue(System.Windows.Shapes.Path.FillProperty, gradient);

            var contentFactory = new FrameworkElementFactory(typeof(ContentPresenter));
            contentFactory.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            contentFactory.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            contentFactory.SetValue(TextBlock.ForegroundProperty, new SolidColorBrush(Color.FromRgb(238, 238, 238)));
            contentFactory.SetValue(TextBlock.FontSizeProperty, 18.0);
            contentFactory.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);

            gridFactory.AppendChild(pathFactory);
            gridFactory.AppendChild(contentFactory);
            template.VisualTree = gridFactory;
            button.Template = template;

            button.Click += (_, _) =>
            {
                dialog.Hide();
                _ = Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                    async () => await CheckFirmwareUpdatesAsync());
            };

            var contentPanel = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            contentPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            contentPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            messageBlock.VerticalAlignment = VerticalAlignment.Center;
            contentPanel.Children.Add(messageBlock);

            Grid.SetRow(button, 1);
            contentPanel.Children.Add(button);

            dialog.DialogContent = contentPanel;
            dialog.Show();
        });
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);

        if (e.Key == Key.Tab)
        {
            e.Handled = false;
        }
    }

    /// <summary>
    /// UpdateButtonStyle 模板中 Grid 的 SizeChanged 事件处理。
    /// 按钮宽度变化时重绘背景形状，并重置进度裁剪到新宽度。
    /// </summary>
    private void UpdateButtonGrid_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is Grid grid)
            RedrawUpdateButtonShape(grid);
    }

    /// <summary>
    /// 根据 Grid 实际宽度重绘背景 Path 的几何体，并重置渐变裁剪到满宽。
    /// 进度动画运行时跳过裁剪重置，避免打断动画。
    /// </summary>
    private void RedrawUpdateButtonShape(Grid grid)
    {
        var w = grid.ActualWidth;
        if (w <= 0) return;

        var geom = $"M0,6 V27 H{w - 6:F4} L{w},21 V0 H6 Z";

        if (grid.FindName("ButtonBackground") is System.Windows.Shapes.Path bg)
        {
            bg.Width = w;
            bg.Data = Geometry.Parse(geom);
        }
        if (grid.FindName("ProgressBackground") is System.Windows.Shapes.Path pg)
        {
            pg.Width = w;
            pg.Data = Geometry.Parse(geom);

            if (!_isUpdating && !_keepProgressHidden)
                pg.Clip = Geometry.Parse($"M-100,0 L{w:F3},0 L{w:F3},21 L{w - 6:F3},27 L-100,27 Z");
        }
    }

    /// <summary>
    /// 个人资料值边框的 SizeChanged 处理：按实际宽高生成几何体，
    /// 保持左上 / 右下 6px 切角不变。形状参考：M{W},5 H11 L5,11 V{H-1} H6.8 H{W-6} L{W},{H-7} V5 Z
    /// </summary>
    private void ValueBorder_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is not Grid grid) return;
        var w = grid.ActualWidth;
        var h = grid.ActualHeight;
        if (w <= 0 || h <= 0) return;

        // 切角尺寸固定 6px
        var geom = $"M{w:F3},5 H11 L5,11 V{h - 1:F3} H6.8 H{w - 6:F3} L{w:F3},{h - 7:F3} V5 Z";

        foreach (var child in grid.Children)
        {
            if (child is System.Windows.Shapes.Path path)
            {
                path.Data = Geometry.Parse(geom);
                break;
            }
        }
    }
}

// ════════════════════════════════════════════════════════════════
// RelayCommand — 本地 ICommand 实现
// ════════════════════════════════════════════════════════════════

// NOTE: This is a local RelayCommand copy used within SettingsUserControl.
// Consider using the shared ViewModels.RelayCommand instead when refactoring.
/// <summary>
/// 本地的 ICommand 实现，用于 SettingsUserControl 内部按钮命令绑定。
/// 建议后续重构时改用共享的 ViewModels.RelayCommand。
/// </summary>
public class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add { CommandManager.RequerySuggested += value; }
        remove { CommandManager.RequerySuggested -= value; }
    }

    public bool CanExecute(object? parameter)
    {
        return _canExecute == null || _canExecute(parameter);
    }

    public void Execute(object? parameter)
    {
        _execute(parameter);
    }
}
