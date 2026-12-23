using System.Configuration;
using System.Data;
using System.Diagnostics;
using System.Windows;
using HITAPEX.Models.Usb;
using HITAPEX.Services;
using HITAPEX.Services.Data;
using HITAPEX.Services.Data.Api;
using HITAPEX.Services.Usb;

namespace HITAPEX;

public partial class App : Application
{
    public static bool IsSessionEnding { get; private set; }
    public static UsbSerialManager? UsbManager { get; private set; }
    public static HidService? HidService { get; private set; }
    public static DeviceProtocolService? ProtocolService { get; private set; }
    public static FirmwareUpdateService? FirmwareUpdater { get; private set; }
    public static FirmwareApiService? FirmwareApi { get; private set; }
    public static ClientInstallerApiService? ClientInstallerApi { get; private set; }
    public static PresetService? PresetService { get; private set; }
    public static UserApiService? UserApi { get; private set; }
    public static TelemetryService? TelemetryService { get; private set; }
    public static GameDataService? GameDataService { get; private set; }
    public static GameProcessMonitor? GameProcessMonitor { get; private set; }

    private SplashWindow? _splash;

#if DEBUG
    /// <summary>临时调试开关：为 true 时启动基座 HID 转向模拟（仅 DEBUG 生效）</summary>
    private const bool EnableBaseHidSimulationForTest = true;
#endif

    /// <summary>Splash 已放弃：若其在超时后才创建成功，应立即自行关闭（P0-10）</summary>
    private volatile bool _splashAbandoned;

    /// <summary>追加开机启动诊断日志（%TEMP%\hxp_boot.log）</summary>
    private static void BootLog(string message)
    {
        try
        {
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hxp_boot.log"),
                $"[{DateTime.Now:HH:mm:ss.fff}] {message}{Environment.NewLine}");
        }
        catch
        {
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // 开机自启诊断标记：用于区分"启动项未触发" vs "进程启动后崩溃"（排障用，失败静默）
        try
        {
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(System.IO.Path.GetTempPath(), "hxp_boot.log"),
                $"[{DateTime.Now:HH:mm:ss.fff}] App.OnStartup entered{Environment.NewLine}");
        }
        catch
        {
        }

        // 全局异常处理尽早注册：splash 与主窗口初始化期间的异常也要能被记录
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            BootLog($"[App] 未观测任务异常: {args.Exception}");
            Debug.WriteLine($"[App] 未观测任务异常: {args.Exception?.Message}");
            args.SetObserved();
        };

        DispatcherUnhandledException += (_, args) =>
        {
            BootLog($"[App] 未处理UI异常: {args.Exception}");
            Debug.WriteLine($"[App] 未处理UI异常: {args.Exception?.Message}");
            args.Handled = true;
        };

        // 初始化本地化服务（必须在显示任何 UI 之前）
        var language = HITAPEX.Properties.Settings.Default.Language ?? "zh-CN";
        LocalizationService.Instance.Initialize(language);

        //在独立 STA 线程上显示 splash，避免主线程初始化阻塞导致动画卡顿
        var splashReady = new ManualResetEventSlim();
        var splashThread = new Thread(() =>
        {
            try
            {
                var splash = new SplashWindow();
                _splash = splash;
                splash.Loaded += (_, _) => splashReady.Set();
                splash.Show();

                // 主线程已放弃等待：立即关闭，不进入消息循环，避免残留置顶窗口
                if (_splashAbandoned)
                {
                    _splash = null;
                    splash.Close();
                    return;
                }

                System.Windows.Threading.Dispatcher.Run();
            }
            catch (Exception ex)
            {
                // Splash 只是装饰性 UI：创建/显示失败不能阻塞主流程
                BootLog($"[App] Splash 启动失败: {ex}");
                Debug.WriteLine($"[App] Splash 启动失败: {ex.Message}");
            }
            finally
            {
                // 成功或失败都释放等待，避免主线程永久阻塞（P0-10）
                splashReady.Set();
            }
        })
        {
            IsBackground = true,
            Name = "SplashThread"
        };
        splashThread.TrySetApartmentState(ApartmentState.STA);
        splashThread.Start();

        // 超时兜底：Splash 卡在构造/加载时继续启动主窗口，而不是永久挂起
        if (!splashReady.Wait(TimeSpan.FromSeconds(5)))
        {
            _splashAbandoned = true;
            BootLog("[App] 等待 Splash 就绪超时，继续启动主窗口");
        }

        InitializeUsbManager();

        var mainWindow = new MainWindow();
        SessionEnding += (_, _) => { IsSessionEnding = true; };

        // Splash 仍在展示：主线程统一把可能导致首次卡顿的重型 UI 预热完毕，
        // 全部完成后再关闭 Splash、显示主窗口，保证主界面与后续切换零卡顿
        mainWindow.PreloadAndWarmUp();

        if (HITAPEX.Properties.Settings.Default.StartMinimizedToTray)
        {
            CloseSplash();
            mainWindow.MinimizeToTray();
        }
        else
        {
            // 先关 splash 再显示主窗口，避免 Topmost splash 关闭时导致主窗口闪烁
            CloseSplash();
            mainWindow.Show();
            // 确保主窗口出现在最上层，不被其他应用遮挡
            mainWindow.Activate();
        }
    }

    /// <summary>
    /// 安全关闭独立线程上的 splash 窗口，并释放线程和 Dispatcher 资源。
    /// 任何异常都只记录日志，不能影响主窗口启动（P0-10）。
    /// </summary>
    private void CloseSplash()
    {
        var splash = _splash;
        _splash = null;
        if (splash == null)
        {
            // Splash 可能仍在创建中：标记放弃，创建成功后由其自行关闭
            _splashAbandoned = true;
            return;
        }

        try
        {
            if (splash.Dispatcher.HasShutdownStarted || splash.Dispatcher.HasShutdownFinished)
                return;

            splash.Dispatcher.Invoke(() =>
            {
                try
                {
                    splash.Close();
                }
                finally
                {
                    // 关闭 Dispatcher 消息循环，释放 STA 线程及所有 WPF 资源
                    splash.Dispatcher.BeginInvokeShutdown(System.Windows.Threading.DispatcherPriority.Normal);
                }
            }, System.Windows.Threading.DispatcherPriority.Normal, CancellationToken.None, TimeSpan.FromSeconds(5));
        }
        catch (Exception ex)
        {
            BootLog($"[App] 关闭 Splash 失败: {ex}");
            Debug.WriteLine($"[App] 关闭 Splash 失败: {ex.Message}");
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // 启动中途退出时 Splash 可能仍存活：先收掉，避免残留置顶窗口
        CloseSplash();

        TelemetryAutoStartService.CancelAll();

        GameProcessMonitor?.Dispose();
        GameProcessMonitor = null;

        TelemetryService?.Dispose();
        TelemetryService = null;
        GameDataService?.Dispose();
        GameDataService = null;
        ClientInstallerApi?.Dispose();
        ClientInstallerApi = null;
        HidService?.Dispose();
        HidService = null;
        UsbManager?.Dispose();
        UsbManager = null;
        base.OnExit(e);
    }

    private void InitializeUsbManager()
    {
        UsbManager = new UsbSerialManager();

        // 注册目标 VID/PID 对（从设备注册表统一管理）
        UsbManager.RegisterTargetDevices(DeviceRegistry.GetAllVidPids());

        UsbManager.DeviceConnected += device =>
        {
            Debug.WriteLine($"[USB] 设备已连接: {device}");

            var descriptor = DeviceRegistry.FindByVidPid(device.Vid, device.Pid);
            if (descriptor != null && descriptor.IsNormalMode(device.Vid, device.Pid))
            {
                DevicePresetStateService.MarkConnected(descriptor.DeviceType, device.DeviceKey);
                _ = DevicePresetNameRefreshService.RefreshAsync(descriptor.DeviceType);
            }
        };

        UsbManager.DeviceDisconnected += device =>
        {
            Debug.WriteLine($"[USB] 设备已断开: {device}");

            var descriptor = DeviceRegistry.FindByVidPid(device.Vid, device.Pid);
            if (descriptor != null)
                DevicePresetStateService.MarkDisconnected(descriptor.DeviceType, device.DeviceKey);
        };

        UsbManager.RawDataReceived += (device, data) =>
        {
            // 原始数据由各业务模块订阅处理
        };

        UsbManager.DeviceError += (device, error) =>
            Debug.WriteLine($"[USB] 设备错误 [{device.DeviceKey}]: {error}");

        // 初始化协议服务和固件更新服务
        ProtocolService = new DeviceProtocolService(UsbManager);
        FirmwareUpdater = new FirmwareUpdateService(UsbManager, ProtocolService);
        FirmwareApi = new FirmwareApiService();
        ClientInstallerApi = new ClientInstallerApiService();
        PresetService = new PresetService();
        UserApi = new UserApiService();

        // 后台异步恢复登录态（fire-and-forget，不阻塞启动）
        _ = Task.Run(async () =>
        {
            var restored = await UserApi.TryRestoreSessionAsync();
            // 登录/续期接口返回的 user 不含头像，需拉取 users/me 补齐完整资料
            if (restored)
                await UserApi.RefreshCurrentUserAsync();
            Debug.WriteLine($"[App] 登录态恢复结果: {restored}, CurrentUser={UserApi.CurrentUser?.Username}");
        });

        // 后台异步刷新官方预设缓存（fire-and-forget，不阻塞启动）
        _ = Task.Run(() => PresetService.EnsureOfficialPresetsRefreshedAsync());
        TelemetryService = new TelemetryService();
        GameDataService = new GameDataService();

        FirmwareUpdater.DebugLog += msg =>
            Debug.WriteLine($"[FirmwareUpdate] {msg}");

        // 初始化 HID 设备服务（与串口并行）
        HidService = new HidService();

        HidService.PedalDataReceived += (device, data) =>
        {
            // 踏板 HID 数据由 PedalParameterControl 订阅处理
            Debug.WriteLine($"[HID] 踏板数据 [{device.DeviceKey}]: 离合={data.ClutchPercent:F1}% 刹车={data.BrakePercent:F1}% 油门={data.GasPercent:F1}%");
        };

        HidService.BaseDataReceived += (device, data) =>
        {
            // 基座 HID 数据由 BaseParameterControl 订阅处理
            Debug.WriteLine($"[HID] 基座数据 [{device.DeviceKey}]: 转向={data.Steering}");
        };

        HidService.WheelDataReceived += (device, data) =>
        {
            // 面盘 HID 数据由 SteeringWheelParameterControl 订阅处理
            //Debug.WriteLine($"[HID] 面盘数据 [{device.DeviceKey}]: 按键位图={BitConverter.ToString(data.ButtonBits)}");
        };

        HidService.Start();
        UsbManager.Start();

#if DEBUG
        // 临时调试模拟：模拟基座 HID 转向数据，验证基座参数页实际转向角与首页面盘转向角显示
        if (EnableBaseHidSimulationForTest)
        {
            HidService.StartBaseSimulationForTest(() =>
            {
                var connected = UsbManager?.ConnectedDevices;
                if (connected == null) return null;

                return connected.FirstOrDefault(d =>
                {
                    var descriptor = DeviceRegistry.FindByVidPid(d.Vid, d.Pid);
                    return descriptor != null && descriptor.DeviceType == DeviceType.Base
                           && descriptor.IsNormalMode(d.Vid, d.Pid);
                });
            });
        }
#endif

        // 初始化已连接设备的预设名缓存；后续热插拔由 DeviceConnected 事件刷新
        foreach (var device in UsbManager.ConnectedDevices)
        {
            var descriptor = DeviceRegistry.FindByVidPid(device.Vid, device.Pid);
            if (descriptor != null && descriptor.IsNormalMode(device.Vid, device.Pid))
                DevicePresetStateService.MarkConnected(descriptor.DeviceType, device.DeviceKey);
        }
        _ = DevicePresetNameRefreshService.RefreshAllAsync();

        GameProcessMonitor = new GameProcessMonitor();
        GameProcessMonitor.Start();
    }
}
