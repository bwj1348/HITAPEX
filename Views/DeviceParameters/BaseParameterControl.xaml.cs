using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using HITAPEX.Models.Usb;
using HITAPEX.Services;
using HITAPEX.Services.Data.Api;
using HITAPEX.Services.Usb;
using SharpVectors.Converters;

namespace HITAPEX.Views.DeviceParameters;

/// <summary>
/// 基座设备参数控制视图。
/// 负责管理基座设备的参数显示、USB 连接状态监控、固件版本检查以及预设方案的加载、匹配与保存。
/// 通过订阅 USB 设备事件实现设备热插拔时的界面实时响应，并支持中英文语言切换。
/// </summary>
public partial class BaseParameterControl : UserControl
{
    // ═══════════════════════════════════════════
    // 设备通信状态字段
    // ═══════════════════════════════════════════

    /// <summary>当前通过 USB 串口连接的基座设备信息，未连接时为 null</summary>
    private UsbDeviceInfo? _connectedBaseDevice;
    /// <summary>设备类型显示名称（可通过语言服务本地化）</summary>
    private string _deviceTypeName = LocalizationService.Instance["Status.DeviceTypeBase"];
    /// <summary>设备型号名称（从 DeviceRegistry 解析）</summary>
    private string _deviceModel = "";
    /// <summary>连接状态文本（已连接/未连接）</summary>
    private string _connectionStatusText = LocalizationService.Instance["DeviceParam.NotConnected"];
    /// <summary>连接状态指示灯颜色（绿色已连接，红色未连接）</summary>
    private string _connectionStatusColor = "#C60E0E";
    /// <summary>设备固件版本号字符串</summary>
    private string _firmwareVersion = LocalizationService.Instance["DeviceParam.UnknownVersion"];
    /// <summary>API 服务器上可用的最新固件版本号，用于判断是否需要提示升级</summary>
    private string? _latestApiFirmwareVersion;

    // ═══════════════════════════════════════════
    // 预设管理字段
    // ═══════════════════════════════════════════

    /// <summary>当前参数是否已被用户修改，用于标记未保存状态</summary>
    private bool _isPresetModified;
    /// <summary>当前应用的预设是否属于个人预设（false 则为官方预设）</summary>
    private bool _isAppliedPresetPersonal;
    /// <summary>当前预设名称，默认为"Default"</summary>
    private string _currentPresetName = LocalizationService.Instance["DeviceParam.Default"];
    /// <summary>从设备上报读取到的预设名称，用于与本地预设进行名称匹配</summary>
    private string _devicePresetName = string.Empty;
    /// <summary>标记控件是否已完成首次初始化，避免重复注册事件</summary>
    private bool _isInitialized;
    /// <summary>标记正在同步转向角预设按钮的选中状态，避免触发滑块赋值造成递归</summary>
    private bool _isSyncingAnglePreset;
    /// <summary>当前已应用预设的参数快照，用于撤回、参数匹配与导出</summary>
    private BasePresetSnapshot? _appliedPresetParameters;
    /// <summary>正在应用预设参数，屏蔽控件变更触发的下发与修改标记</summary>
    private bool _isApplyingPreset;

    // ═══════════════════════════════════════════
    // 参数通信状态字段
    // ═══════════════════════════════════════════

    /// <summary>正在向设备下发参数，避免重入</summary>
    private bool _isSendingParameters;

    /// <summary>正在拖动滑动条：拖动期间只更新界面，松开后统一提交一次参数</summary>
    private bool _isSliderDragging;

    /// <summary>
    /// 正在从设备同步参数，屏蔽控件变更触发的下发反馈。
    /// 同步过程中控件值变化会触发 OnParameterModified，
    /// 此时若不下发保护则会把刚从设备读到的值又写回设备。
    /// </summary>
    private bool _isApplyingParameters;

    // ═══════════════════════════════════════════
    // 实际转向角实时显示字段
    // ═══════════════════════════════════════════

    /// <summary>角度显示条画布宽度与中心点 X 坐标</summary>
    private const double AngleBarWidth = 380;
    private const double AngleBarCenterX = 190;

    /// <summary>HID 实时转向数据（后台线程写入，UI 线程按帧合并读取）</summary>
    private readonly object _steeringHidLock = new();
    private bool _hasSteeringHid;
    private ushort _latestSteeringRaw;
    private int _steeringUiUpdatePending;
    private LinearGradientBrush? _angleProgressBrush;

    /// <summary>获取当前是否存在未保存的参数修改</summary>
    public bool HasUnsavedChanges => _isPresetModified;

    // ═══════════════════════════════════════════
    // 构造函数与初始化
    // ═══════════════════════════════════════════

    /// <summary>
    /// 初始化基座参数控件，注册 Loaded 事件以便在界面加载完成后执行设备检测与预设刷新。
    /// </summary>
    public BaseParameterControl()
    {
        InitializeComponent();
        UpdateMaxLimitAngleRange();
        UpdateAngleScaleLabels();
        SyncAnglePresetSelection();
        UpdateMaxAngleInputText();
        ApplySafeModeFixedValues();
        Loaded += BaseParameterControl_Loaded;
    }

    /// <summary>
    /// 控件首次加载时执行初始化：订阅 USB 设备事件、注册语言切换回调，
    /// 并刷新设备信息与预设显示。
    /// </summary>
    private async void BaseParameterControl_Loaded(object sender, RoutedEventArgs e)
    {
        // 仅首次加载时执行一次性初始化，避免重复注册事件
        if (!_isInitialized)
        {
            _isInitialized = true;
            SubscribeUsbSerialEvents();
            LocalizationService.Instance.PropertyChanged += OnLanguageChanged;
            InitializeSteppedSliders();
            InitializeSliderDragCommit();
        }

        // 每次页面切换回来时刷新设备信息和预设显示
        await RefreshDeviceInfoAsync();
        UpdatePresetDisplay();
    }

    // ═══════════════════════════════════════════
    // 设备通信
    // ═══════════════════════════════════════════

    /// <summary>
    /// 刷新设备连接信息。
    /// 从 USB 管理器获取当前连接的所有设备，筛选出处于正常模式（非更新模式）的基座设备，
    /// 并读取其型号、固件版本、设备端预设名称等信息。
    /// </summary>
    public async Task RefreshDeviceInfoAsync()
    {
        try
        {
            // 获取当前所有 USB 连接的设备列表
            var connectedDevices = App.UsbManager?.ConnectedDevices
                ?? System.Collections.ObjectModel.ReadOnlyCollection<UsbDeviceInfo>.Empty;

            // 筛选处于正常模式（非更新模式）的基座设备：
            // 1. 通过 VID/PID 在 DeviceRegistry 中查找设备描述符
            // 2. 设备类型必须为 Base（基座）
            // 3. 设备必须处于正常模式（IsNormalMode 返回 true），排除更新模式设备
            _connectedBaseDevice = connectedDevices.FirstOrDefault(d =>
            {
                var descriptor = DeviceRegistry.FindByVidPid(d.Vid, d.Pid);
                return descriptor != null && descriptor.DeviceType == DeviceType.Base
                       && descriptor.IsNormalMode(d.Vid, d.Pid);
            });

            if (_connectedBaseDevice != null)
            {
                // 设备已连接：解析型号名称，更新连接状态文本和颜色
                var descriptor = DeviceRegistry.FindByVidPid(_connectedBaseDevice.Vid, _connectedBaseDevice.Pid);
                _deviceModel = descriptor?.ModelName ?? "";
                ApplyMaxTorqueFullScale(descriptor?.MaxTorqueNm ?? 0);
                _connectionStatusText = LocalizationService.Instance["DeviceParam.ConnectedDirect"];
                _connectionStatusColor = "#179548"; // 绿色表示已连接

                // 通过协议服务获取设备固件版本号与基座温度
                if (App.ProtocolService != null && App.FirmwareUpdater != null)
                {
                    var deviceInfo = await App.FirmwareUpdater.GetDeviceInfoAsync(
                        _connectedBaseDevice, DeviceType.Base);
                    _firmwareVersion = deviceInfo?.VersionString ?? LocalizationService.Instance["DeviceParam.Unknown"];
                    UpdateBaseTemperatureDisplay(deviceInfo?.BaseTemperature);
                }
            }
            else
            {
                // 未找到已连接的基座设备，恢复未连接状态
                SetDisconnected();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BaseControl] 刷新设备信息异常: {ex.Message}");
            SetDisconnected();
        }

        // 更新连接状态指示灯与文本显示
        UpdateConnectionStatusDisplay();

        // 固件版本检查采用 fire-and-forget 模式：
        // API 服务器不可达时可能阻塞 15 秒以上，不应延迟后续 USB 参数获取命令
        _ = CheckFirmwareVersionAsync();

        // 获取基座参数并同步 UI
        await FetchBaseParametersAsync();

        // 获取基座力反馈映射曲线并同步 UI
        await FetchBaseFfbCurveAsync();

        // 从设备获取预设名称
        await FetchPresetNameAsync();

        // 尝试将设备上报的预设名称匹配到本地已保存的预设
        TryMatchLocalPreset();
    }

    /// <summary>
    /// 对比设备上报的预设名称和参数与本地预设，若完全匹配则视为本地预设。
    /// 匹配优先级：个人预设 > 官方预设。
    /// </summary>
    private void TryMatchLocalPreset()
    {
        // 如果设备未上报预设名称、无参数基线或预设服务不可用，跳过匹配
        if (string.IsNullOrEmpty(_devicePresetName) || _appliedPresetParameters == null || App.PresetService == null)
            return;

        try
        {
            // 加载本地个人预设和官方预设
            var officialPresets = App.PresetService.LoadOfficialPresets(DeviceType.Base);
            var personalPresets = App.PresetService.LoadPersonalPresets(DeviceType.Base);

            // 先查个人预设，再查官方预设（个人预设优先级更高）
            PresetItem? matched = personalPresets.FirstOrDefault(p => p.Name == _devicePresetName);
            bool isPersonal = true;
            if (matched == null)
            {
                matched = officialPresets.FirstOrDefault(p => p.Name == _devicePresetName);
                isPersonal = false;
            }

            // 名称和参数均匹配时才视为本地预设，避免同名但参数已被修改时误判
            if (matched?.BaseParameters != null && _appliedPresetParameters.ParametersEqual(matched.BaseParameters))
            {
                _currentPresetName = matched.Name;
                _isAppliedPresetPersonal = isPersonal;
                _devicePresetName = string.Empty; // 清空设备预设名，表示已匹配到本地
                Debug.WriteLine($"[BaseControl] 设备预设匹配到本地{(isPersonal ? "个人" : "官方")}预设: {matched.Name}");
                UpdatePresetDisplay();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BaseControl] 匹配本地预设异常: {ex.Message}");
        }
    }

    /// <summary>
    /// 通过串口协议从设备获取当前预设名称。
    /// 获取到名称后存储到 _devicePresetName，后续由 TryMatchLocalPreset 进行本地匹配。
    /// </summary>
    private async Task FetchPresetNameAsync()
    {
        if (_connectedBaseDevice == null || App.ProtocolService == null)
            return;

        try
        {
            var name = await App.ProtocolService.GetPresetNameAsync(_connectedBaseDevice.DeviceKey, DeviceType.Base);
            if (name != null)
            {
                _devicePresetName = name;
                // 如果当前处于默认预设且未修改，刷新预设显示以反映设备端预设名
                if (_currentPresetName == LocalizationService.Instance["DeviceParam.Default"] && !_isPresetModified)
                    UpdatePresetDisplay();
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BaseControl] 获取预设名称异常: {ex.Message}");
        }
    }

    /// <summary>
    /// 将预设名称通过串口协议下发到设备。
    /// 用于在应用预设后将名称写入设备，使设备端能够显示当前使用的预设信息。
    /// </summary>
    private void SendPresetName(string name)
    {
        if (_connectedBaseDevice == null || App.ProtocolService == null)
            return;

        try
        {
            App.ProtocolService.SetPresetName(_connectedBaseDevice.DeviceKey, DeviceType.Base, name);
            Debug.WriteLine($"[BaseControl] 预设名称已下发: {name}");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BaseControl] 下发预设名称异常: {ex.Message}");
        }
    }

    // ═══════════════════════════════════════════
    // 基座参数获取与下发（0x2101）
    // ═══════════════════════════════════════════

    /// <summary>向设备下发获取基座参数命令，并根据响应更新 UI</summary>
    private async Task FetchBaseParametersAsync()
    {
        if (_connectedBaseDevice == null || App.ProtocolService == null)
            return;

        try
        {
            var cmd = DeviceProtocolService.BuildGetBaseParametersCommand();
            var response = await App.ProtocolService.SendCommandAsync(_connectedBaseDevice.DeviceKey, cmd);
            if (response == null) return;

            var parameters = DeviceProtocolService.ParseBaseParametersResponse(response);
            if (parameters != null)
                ApplyBaseParameters(parameters);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BaseControl] 获取基座参数异常: {ex.Message}");
        }
    }

    /// <summary>向设备下发获取基座力反馈映射曲线命令，并根据响应更新缓存</summary>
    private async Task FetchBaseFfbCurveAsync()
    {
        if (_connectedBaseDevice == null || App.ProtocolService == null)
            return;

        try
        {
            var cmd = DeviceProtocolService.BuildGetBaseFfbCurveCommand();
            var response = await App.ProtocolService.SendCommandAsync(_connectedBaseDevice.DeviceKey, cmd);
            if (response == null) return;

            var curve = DeviceProtocolService.ParseBaseFfbCurveResponse(response);
            if (curve == null) return;

            ApplyFfbCurve(curve.Xs, curve.Ys);

            // 曲线属于预设内容，读取成功后刷新基线快照
            if (_appliedPresetParameters != null)
                _appliedPresetParameters = CaptureCurrentParameters();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BaseControl] 获取力反馈映射曲线异常: {ex.Message}");
        }
    }

    /// <summary>
    /// 将协议解析的基座参数应用到 UI 控件，并把设备上报参数作为预设基线。
    /// </summary>
    private void ApplyBaseParameters(BaseParametersResponse p)
    {
        ApplyParameterValues(p);

        // 设备上报参数作为首次基线预设
        _appliedPresetParameters = CaptureCurrentParameters();
        _currentPresetName = LocalizationService.Instance["DeviceParam.Default"];
        _isAppliedPresetPersonal = false;
        _isPresetModified = false;
        UpdatePresetDisplay();

        Debug.WriteLine("[BaseControl] 基座参数已从设备同步到 UI");
    }

    /// <summary>将预设快照应用到 UI 控件</summary>
    private void ApplyPresetSnapshot(BasePresetSnapshot p)
    {
        ApplyParameterValues(ToResponse(p));
        ApplyFfbCurve(p.FfbCurveXs, p.FfbCurveYs);
    }

    /// <summary>
    /// 把参数值写入 UI 控件。
    /// 应用期间设 _isApplyingParameters=true，阻止控件变更触发的参数回写。
    /// </summary>
    private void ApplyParameterValues(BaseParametersResponse p)
    {
        _isApplyingParameters = true;
        try
        {
            // 工作模式最先应用：安全模式会锁定最大扭矩与回盘速度
            ApplyTorqueMode(p.TorqueMode);

            // 最大转向角先于硬锁限位角应用，限位角上限跟随最大转向角
            SetSliderValue(MaxAngleSlider, p.MaxSteeringAngle);
            SetSliderValue(MaxLimitAngleSlider, p.HardLockAngle);

            ApplyLimitStrength(p.LimitStrength);

            SetSliderValue(MechDampingSlider, p.MechDamping);
            SetSliderValue(MechFrictionSlider, p.MechFriction);
            SetSliderValue(MechInertiaSlider, p.MechInertia);
            SetSliderValue(MechRecenterSlider, p.MechCentering);

            SetSliderValue(MaxTorqueSlider, p.MaxTorque);
            UpdateMaxTorqueNm(MaxTorqueSlider.Value);
            SetSliderValue(FfbGainSlider, p.FfbGain);
            SetSliderValue(RoadDetailSlider, p.RoadDetailGain);
            SetSliderValue(FfbSmoothingSlider, p.FfbSmoothing);
            SetSliderValue(TorqueChangeRateSlider, p.TorqueChangeRate);
            SetSliderValue(WheelReturnSpeedSlider, p.WheelReturnSpeed);

            SetSliderValue(GameDampingSlider, p.GameDamping);
            SetSliderValue(GameFrictionSlider, p.GameFriction);
            SetSliderValue(GameInertiaSlider, p.GameInertia);
            SetSliderValue(GameRecenterSlider, p.GameCentering);
            SetSliderValue(GearShiftVibrationSlider, p.GearShiftVibration);

            InvertFfbToggle.IsChecked = p.ForceReverse == 1;

            // 睡眠时间、待机灯效的界面下拉顺序与协议枚举顺序不同，需做映射
            SleepLightTimeCombo.SelectedIndex = SleepTimeFromProtocol(p.SleepLightTime);
            StandbyEffectCombo.SelectedIndex = p.StandbyLightEffect == 0 ? 1 : 0;
            SetSliderValue(SpeedSlider, p.LightEffectSpeed);

            BaseBluetoothToggle.IsChecked = p.BaseBluetooth == 1;
            ApplyFanSpeed(p.FanSpeed);

            // 安全模式下 UI 固定显示 2Nm / 20%，与手动切换安全模式的约束保持一致
            if (p.TorqueMode == 0)
                ApplySafeModeFixedValues();
        }
        finally
        {
            _isApplyingParameters = false;
        }
    }

    /// <summary>把预设快照转换为协议响应模型，便于复用 UI 应用逻辑</summary>
    private static BaseParametersResponse ToResponse(BasePresetSnapshot p)
    {
        return new BaseParametersResponse
        {
            MaxSteeringAngle = p.MaxSteeringAngle,
            HardLockAngle = p.HardLockAngle,
            LimitStrength = p.LimitStrength,
            MechDamping = p.MechDamping,
            MechFriction = p.MechFriction,
            MechInertia = p.MechInertia,
            MechCentering = p.MechCentering,
            MaxTorque = p.MaxTorque,
            FfbGain = p.FfbGain,
            RoadDetailGain = p.RoadDetailGain,
            FfbSmoothing = p.FfbSmoothing,
            TorqueChangeRate = p.TorqueChangeRate,
            WheelReturnSpeed = p.WheelReturnSpeed,
            GameDamping = p.GameDamping,
            GameFriction = p.GameFriction,
            GameInertia = p.GameInertia,
            GameCentering = p.GameCentering,
            GearShiftVibration = p.GearShiftVibration,
            ForceReverse = p.ForceReverse,
            SleepLightTime = p.SleepLightTime,
            StandbyLightEffect = p.StandbyLightEffect,
            LightEffectSpeed = p.LightEffectSpeed,
            BaseBluetooth = p.BaseBluetooth,
            FanSpeed = p.FanSpeed,
            TorqueMode = p.TorqueMode,
        };
    }

    /// <summary>把设备上报的力反馈曲线写入缓存（协议字节值）</summary>
    private void ApplyFfbCurve(byte[] xs, byte[] ys)
    {
        if (xs.Length < 5 || ys.Length < 5)
            return;

        for (var i = 0; i < 5; i++)
        {
            _ffbCurveXs[i] = xs[i];
            _ffbCurveYs[i] = ys[i];
        }
    }

    /// <summary>把预设中的力反馈曲线写入缓存（夹紧到 0-100）</summary>
    private void ApplyFfbCurve(int[]? xs, int[]? ys)
    {
        if (xs is not { Length: 5 } || ys is not { Length: 5 })
            return;

        for (var i = 0; i < 5; i++)
        {
            _ffbCurveXs[i] = Math.Clamp(xs[i], 0, 100);
            _ffbCurveYs[i] = Math.Clamp(ys[i], 0, 100);
        }
    }

    /// <summary>将当前 UI 参数捕获为快照（枚举字段使用协议原始值）</summary>
    private BasePresetSnapshot CaptureCurrentParameters()
    {
        return new BasePresetSnapshot
        {
            MaxSteeringAngle = (ushort)Math.Round(MaxAngleSlider.Value),
            HardLockAngle = (ushort)Math.Round(MaxLimitAngleSlider.Value),
            LimitStrength = GetSelectedLimitStrength(),
            MechDamping = (byte)Math.Round(MechDampingSlider.Value),
            MechFriction = (byte)Math.Round(MechFrictionSlider.Value),
            MechInertia = (byte)Math.Round(MechInertiaSlider.Value),
            MechCentering = (byte)Math.Round(MechRecenterSlider.Value),
            MaxTorque = (byte)Math.Round(MaxTorqueSlider.Value),
            FfbGain = (byte)Math.Round(FfbGainSlider.Value),
            RoadDetailGain = (byte)Math.Round(RoadDetailSlider.Value),
            FfbSmoothing = (byte)Math.Round(FfbSmoothingSlider.Value),
            TorqueChangeRate = (byte)Math.Round(TorqueChangeRateSlider.Value),
            WheelReturnSpeed = (byte)Math.Round(WheelReturnSpeedSlider.Value),
            GameDamping = (byte)Math.Round(GameDampingSlider.Value),
            GameFriction = (byte)Math.Round(GameFrictionSlider.Value),
            GameInertia = (byte)Math.Round(GameInertiaSlider.Value),
            GameCentering = (byte)Math.Round(GameRecenterSlider.Value),
            GearShiftVibration = (byte)Math.Round(GearShiftVibrationSlider.Value),
            ForceReverse = (byte)(InvertFfbToggle.IsChecked == true ? 1 : 0),
            SleepLightTime = SleepTimeToProtocol(SleepLightTimeCombo.SelectedIndex),
            StandbyLightEffect = (byte)(StandbyEffectCombo.SelectedIndex == 0 ? 1 : 0),
            LightEffectSpeed = (byte)Math.Round(SpeedSlider.Value),
            BaseBluetooth = (byte)(BaseBluetoothToggle.IsChecked == true ? 1 : 0),
            FanSpeed = GetSelectedFanSpeed(),
            TorqueMode = (byte)(HighTorqueToggle.IsChecked == true ? 1 : 0),
            FfbCurveXs = (int[])_ffbCurveXs.Clone(),
            FfbCurveYs = (int[])_ffbCurveYs.Clone(),
        };
    }

    /// <summary>构建并发送基座参数命令到已连接的基座设备</summary>
    private void SendBaseParameters()
    {
        if (_connectedBaseDevice == null || _isSendingParameters || _isApplyingParameters)
            return;

        try
        {
            _isSendingParameters = true;

            var p = CaptureCurrentParameters();
            var cmd = DeviceProtocolService.BuildSetBaseParametersCommand(
                p.MaxSteeringAngle, p.HardLockAngle, p.LimitStrength,
                p.MechDamping, p.MechFriction, p.MechInertia, p.MechCentering,
                p.MaxTorque, p.FfbGain, p.RoadDetailGain,
                p.FfbSmoothing, p.TorqueChangeRate, p.WheelReturnSpeed,
                p.GameDamping, p.GameFriction, p.GameInertia, p.GameCentering,
                p.GearShiftVibration, p.ForceReverse,
                p.SleepLightTime, p.StandbyLightEffect, p.LightEffectSpeed,
                p.BaseBluetooth, p.FanSpeed, p.TorqueMode);

            App.UsbManager?.SendToDevice(_connectedBaseDevice.DeviceKey, cmd);
            Debug.WriteLine($"[BaseControl] 基座参数已发送到 {_connectedBaseDevice.DeviceKey}");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BaseControl] 发送基座参数异常: {ex.Message}");
        }
        finally
        {
            _isSendingParameters = false;
        }
    }

    /// <summary>构建并发送基座力反馈映射曲线命令（0x2111）到已连接的基座设备</summary>
    private void SendBaseFfbCurve()
    {
        if (_connectedBaseDevice == null || _isSendingParameters || _isApplyingParameters)
            return;

        try
        {
            _isSendingParameters = true;

            var cmd = DeviceProtocolService.BuildSetBaseFfbCurveCommand(
                ToCurveBytes(_ffbCurveXs), ToCurveBytes(_ffbCurveYs));

            App.UsbManager?.SendToDevice(_connectedBaseDevice.DeviceKey, cmd);
            Debug.WriteLine($"[BaseControl] 力反馈映射曲线已发送到 {_connectedBaseDevice.DeviceKey}");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BaseControl] 发送力反馈映射曲线异常: {ex.Message}");
        }
        finally
        {
            _isSendingParameters = false;
        }
    }

    /// <summary>把曲线点值夹紧为 0-100 的协议字节数组</summary>
    private static byte[] ToCurveBytes(int[] values)
    {
        var result = new byte[5];
        for (var i = 0; i < 5; i++)
            result[i] = (byte)Math.Clamp(i < values.Length ? values[i] : 0, 0, 100);
        return result;
    }

    /// <summary>
    /// 基座对中：把当前转向轴位置设置为中点（0x21EE）。
    /// </summary>
    private void CenterBaseButton_Click(object sender, RoutedEventArgs e)
    {
        if (_connectedBaseDevice == null)
        {
            Debug.WriteLine("[BaseControl] 对中命令未发送：基座未连接");
            return;
        }

        try
        {
            var cmd = DeviceProtocolService.BuildSetBaseCenterCommand();
            App.UsbManager?.SendToDevice(_connectedBaseDevice.DeviceKey, cmd);
            Debug.WriteLine($"[BaseControl] 对中命令已发送到 {_connectedBaseDevice.DeviceKey}");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BaseControl] 发送对中命令异常: {ex.Message}");
        }
    }

    /// <summary>把滑动条数值夹紧到自身范围后写入</summary>
    private static void SetSliderValue(Slider slider, double value)
    {
        slider.Value = Math.Clamp(value, slider.Minimum, slider.Maximum);
    }

    /// <summary>应用工作模式：0=安全模式，1=高扭矩模式（程序化切换不弹确认窗）</summary>
    private void ApplyTorqueMode(byte torqueMode)
    {
        if (torqueMode == 1)
        {
            _suppressHighTorqueToggleDialog = true;
            try
            {
                HighTorqueToggle.IsChecked = true;
            }
            finally
            {
                _suppressHighTorqueToggleDialog = false;
            }
        }
        else
        {
            SafeModeToggle.IsChecked = true;
        }
    }

    /// <summary>应用限位力度单选状态</summary>
    private void ApplyLimitStrength(byte limitStrength)
    {
        switch (limitStrength)
        {
            case 0:
                LimitSoftRadio.IsChecked = true;
                break;
            case 2:
                LimitHardRadio.IsChecked = true;
                break;
            default:
                LimitMediumRadio.IsChecked = true;
                break;
        }
    }

    /// <summary>应用风扇转速单选状态</summary>
    private void ApplyFanSpeed(byte fanSpeed)
    {
        switch (fanSpeed)
        {
            case 0:
                FanGentleRadio.IsChecked = true;
                break;
            case 1:
                FanModerateRadio.IsChecked = true;
                break;
            case 2:
                FanStrongRadio.IsChecked = true;
                break;
            default:
                FanSmartRadio.IsChecked = true;
                break;
        }
    }

    /// <summary>读取当前限位力度单选值（0：柔和，1：均衡，2：强劲）</summary>
    private byte GetSelectedLimitStrength()
    {
        if (LimitSoftRadio?.IsChecked == true) return 0;
        if (LimitHardRadio?.IsChecked == true) return 2;
        return 1;
    }

    /// <summary>读取当前风扇转速单选值（0：轻柔，1：适中，2：强力，3：智能）</summary>
    private byte GetSelectedFanSpeed()
    {
        if (FanGentleRadio?.IsChecked == true) return 0;
        if (FanModerateRadio?.IsChecked == true) return 1;
        if (FanStrongRadio?.IsChecked == true) return 2;
        return 3;
    }

    /// <summary>协议睡眠灯光时间 → 界面下拉索引（界面顺序：5/10/15/30/60分钟、从不）</summary>
    private static int SleepTimeFromProtocol(byte value)
    {
        return value switch
        {
            1 => 0,
            2 => 1,
            3 => 2,
            4 => 3,
            5 => 4,
            _ => 5
        };
    }

    /// <summary>界面下拉索引 → 协议睡眠灯光时间（0：从不，1：5分钟 … 5：60分钟）</summary>
    private static byte SleepTimeToProtocol(int comboIndex)
    {
        return comboIndex switch
        {
            0 => 1,
            1 => 2,
            2 => 3,
            3 => 4,
            4 => 5,
            _ => 0
        };
    }

    /// <summary>普通百分比滑动条变化：同步下发基座参数</summary>
    private void BaseSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        => OnParameterModified();

    /// <summary>限位力度单选变化：同步下发基座参数</summary>
    private void LimitStrengthRadio_Checked(object sender, RoutedEventArgs e)
        => OnParameterModified();

    /// <summary>风扇转速单选变化：同步下发基座参数</summary>
    private void FanSpeedRadio_Checked(object sender, RoutedEventArgs e)
        => OnParameterModified();

    /// <summary>开关类参数变化：同步下发基座参数</summary>
    private void BaseToggle_Changed(object sender, RoutedEventArgs e)
        => OnParameterModified();

    /// <summary>下拉选择类参数变化：同步下发基座参数</summary>
    private void BaseCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        => OnParameterModified();

    // ═══════════════════════════════════════════
    // 连接状态与UI显示更新
    // ═══════════════════════════════════════════

    /// <summary>
    /// 设置断开连接状态，重置所有设备相关字段为默认值。
    /// 包括清空设备信息、重置预设状态、恢复未连接的颜色和文本。
    /// </summary>
    private void SetDisconnected()
    {
        _connectedBaseDevice = null;
        _deviceModel = "";
        _connectionStatusText = LocalizationService.Instance["DeviceParam.NotConnected"];
        _connectionStatusColor = "#C60E0E"; // 红色表示未连接
        _firmwareVersion = LocalizationService.Instance["DeviceParam.UnknownVersion"];
        UpdateBaseTemperatureDisplay(null);

        // 清空实际转向角实时数据并恢复为 "--"
        lock (_steeringHidLock)
        {
            _hasSteeringHid = false;
            _latestSteeringRaw = 0;
        }
        UpdateActualAngleDisplay();

        // 未连接时恢复默认满量程扭矩，避免沿用上一个型号的 Nm 换算
        ApplyMaxTorqueFullScale(0);

        // 重置预设状态：恢复为默认预设，清除修改标记
        _appliedPresetParameters = null;
        _currentPresetName = LocalizationService.Instance["DeviceParam.Default"];
        _devicePresetName = string.Empty;
        _isPresetModified = false;
        _isAppliedPresetPersonal = false;
    }

    /// <summary>
    /// 刷新连接状态 UI 显示：更新设备型号文本、连接状态文本、固件版本文本，
    /// 并根据连接状态设置 7 个连接指示图标（ConnStatusIcon1-7）的描边颜色。
    /// </summary>
    private void UpdateConnectionStatusDisplay()
    {
        // 更新设备型号显示（例如 "基座 HITAPEX-Base"）
        if (DeviceModelName != null)
            DeviceModelName.Text = BuildDeviceDisplayName();

        // 更新连接状态文本
        if (ConnectionStatusText != null)
            ConnectionStatusText.Text = _connectionStatusText;

        // 更新固件版本显示
        if (FirmwareVersionText != null)
            FirmwareVersionText.Text = _firmwareVersion;

        // 将颜色字符串解析为 Brush，统一设置 7 个连接状态图标的描边颜色
        var color = (Color)ColorConverter.ConvertFromString(_connectionStatusColor);
        var brush = new SolidColorBrush(color);
        var iconPaths = new[] { ConnStatusIcon1, ConnStatusIcon2, ConnStatusIcon3,
                                ConnStatusIcon4, ConnStatusIcon5, ConnStatusIcon6, ConnStatusIcon7 };
        foreach (var path in iconPaths)
        {
            if (path != null)
                path.Stroke = brush;
        }
    }

    // ═══════════════════════════════════════════
    // 固件版本检查
    // ═══════════════════════════════════════════

    /// <summary>
    /// 异步检查设备固件版本是否为最新。
    /// 通过 FirmwareApi 按当前设备的 VID/PID 查询推荐固件，并与设备当前版本进行对比。
    /// 如果有更新版本可用，则显示新版本提示边框（NewVersionAvailableBorder）。
    /// </summary>
    private async Task CheckFirmwareVersionAsync()
    {
        try
        {
            // 固件版本未知或为空时，不检查更新，隐藏提示边框
            if (App.FirmwareApi == null || string.IsNullOrEmpty(_firmwareVersion) || _firmwareVersion == LocalizationService.Instance["DeviceParam.UnknownVersion"] || _firmwareVersion == LocalizationService.Instance["DeviceParam.Unknown"])
            {
                if (NewVersionAvailableBorder != null)
                    NewVersionAvailableBorder.Visibility = Visibility.Collapsed;
                return;
            }

            // 设备未连接时，无法获取 VID/PID，隐藏提示边框
            if (_connectedBaseDevice == null)
            {
                if (NewVersionAvailableBorder != null)
                    NewVersionAvailableBorder.Visibility = Visibility.Collapsed;
                return;
            }

            // 获取当前设备的 VID/PID 用于固件匹配
            var vid = _connectedBaseDevice.Vid;
            var pid = _connectedBaseDevice.Pid;

            // 按 VID/PID 查询该设备的推荐固件（公开接口，失败时静默隐藏提示）
            var query = await App.FirmwareApi.GetRecommendedAsync(vid, pid);
            if (!query.IsSuccess)
            {
                Debug.WriteLine($"[BaseControl] 固件查询失败: {query.Status} {query.ErrorMessage}");
                if (NewVersionAvailableBorder != null)
                    NewVersionAvailableBorder.Visibility = Visibility.Collapsed;
                return;
            }

            // 基座主固件对应主控芯片组件
            var matched = FirmwareApiService.SelectSingleComponentFirmware(query.Firmwares);

            // 使用版本比较工具判断 API 上的版本是否比设备当前版本更新
            if (matched != null && Services.Usb.FirmwareUpdateService.IsNewerVersion(_firmwareVersion, matched.Version))
            {
                _latestApiFirmwareVersion = matched.Version;
                // 显示"新版本可用"提示边框
                if (NewVersionAvailableBorder != null)
                    NewVersionAvailableBorder.Visibility = Visibility.Visible;
            }
            else
            {
                _latestApiFirmwareVersion = null;
                if (NewVersionAvailableBorder != null)
                    NewVersionAvailableBorder.Visibility = Visibility.Collapsed;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BaseControl] 固件版本检查异常: {ex.Message}");
        }
    }

    /// <summary>
    /// 点击"新版本可用"提示，跳转到设置页面的固件更新标签页。
    /// </summary>
    private void NewVersionAvailable_Click(object sender, MouseButtonEventArgs e)
    {
        // 获取主窗口并切换到设置页面
        if (Window.GetWindow(this) is MainWindow mainWindow)
        {
            var vm = mainWindow.DataContext as ViewModels.MainWindowViewModel;
            if (vm != null)
            {
                // 在导航列表中查找设置项
                var settingsItem = vm.NavigationItems.FirstOrDefault(n => n.Name == "Settings");
                if (settingsItem != null)
                {
                    vm.SelectedNavigationItem = settingsItem;
                    // 延迟到界面加载完成后再切换固件更新标签页，确保 SettingsView 已初始化
                    Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, () =>
                    {
                        var settingsView = vm.CurrentView as SettingsUserControl;
                        settingsView?.SwitchToFirmwareUpdateTab();
                    });
                }
            }
        }
        e.Handled = true;
    }

    // ═══════════════════════════════════════════
    // USB 设备热插拔事件处理
    // ═══════════════════════════════════════════

    /// <summary>
    /// 订阅 USB 串口设备的连接与断开事件。
    /// 当用户在应用运行时插入或拔出设备时，UI 能够实时响应，刷新设备信息和预设状态。
    /// </summary>
    private void SubscribeUsbSerialEvents()
    {
        if (App.UsbManager != null)
        {
            App.UsbManager.DeviceConnected += OnUsbDeviceConnected;
            App.UsbManager.DeviceDisconnected += OnUsbDeviceDisconnected;
        }

        // 订阅设备信息帧（含设备周期主动上报的 C10181），实时刷新基座温度
        if (App.ProtocolService != null)
            App.ProtocolService.DeviceInfoReceived += OnProtocolDeviceInfoReceived;

        // 订阅基座 HID 数据，实时刷新实际转向角数值与角度显示条
        if (App.HidService != null)
            App.HidService.BaseDataReceived += OnBaseHidDataReceived;
    }

    /// <summary>基座 HID 数据回调（后台线程）：记录最新原始转向值并合并排队刷新 UI</summary>
    private void OnBaseHidDataReceived(UsbDeviceInfo device, HidBaseData data)
    {
        if (_connectedBaseDevice == null) return;
        if (device.Vid != _connectedBaseDevice.Vid || device.Pid != _connectedBaseDevice.Pid) return;

        lock (_steeringHidLock)
        {
            _latestSteeringRaw = data.Steering;
            _hasSteeringHid = true;
        }

        if (Interlocked.Exchange(ref _steeringUiUpdatePending, 1) == 0)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
            {
                Interlocked.Exchange(ref _steeringUiUpdatePending, 0);
                UpdateActualAngleDisplay();
            }));
        }
    }

    /// <summary>
    /// 按最新 HID 转向值刷新实际转向角数值与角度显示条。
    /// 角度范围为 ±(最大转向角/2)，显示条以中心为 0°，向左右按比例延伸。
    /// </summary>
    private void UpdateActualAngleDisplay()
    {
        if (ActualAngleText == null || MaxAngleSlider == null) return;

        ushort raw;
        bool hasData;
        lock (_steeringHidLock)
        {
            raw = _latestSteeringRaw;
            hasData = _hasSteeringHid;
        }

        if (_connectedBaseDevice == null || !hasData)
        {
            ActualAngleText.Text = "--";
            UpdateActualAngleBar(0, 0);
            return;
        }

        var halfAngle = MaxAngleSlider.Value / 2.0;
        var angle = ConvertSteeringRawToAngle(raw, halfAngle);
        ActualAngleText.Text = $"{Math.Round(angle):0}°";
        UpdateActualAngleBar(angle, halfAngle);
    }

    /// <summary>原始转向值（0-65535，0x8000 归中）换算为有符号角度</summary>
    private static double ConvertSteeringRawToAngle(ushort raw, double halfAngle)
    {
        if (halfAngle <= 0) return 0;
        var normalized = (raw - 32768.0) / 32768.0;
        return Math.Clamp(normalized * halfAngle, -halfAngle, halfAngle);
    }

    /// <summary>按当前角度与半量程比例更新角度显示条的红色进度段与渐变方向</summary>
    private void UpdateActualAngleBar(double angle, double halfAngle)
    {
        if (AngleProgressRightPath == null || AngleProgressLeftPath == null) return;

        var ratio = halfAngle > 0 ? Math.Clamp(angle / halfAngle, -1, 1) : 0;
        var endX = AngleBarCenterX + ratio * (AngleBarWidth / 2.0);

        AngleProgressRightPath.Visibility = Visibility.Collapsed;
        AngleProgressLeftPath.Visibility = Visibility.Collapsed;

        var brush = EnsureAngleProgressBrush();

        if (ratio > 0 && endX > 202.0)
        {
            var end = Math.Min(endX, AngleBarWidth);
            AngleProgressRightPath.Data = Geometry.Parse(FormattableString.Invariant(
                $"M202 0H{end - 2.5:F2}C{end - 1.11929:F2} 0 {end:F2} 1.11929 {end:F2} 2.5C{end:F2} 3.88071 {end - 1.11929:F2} 5 {end - 2.5:F2} 5L199 5L202 0Z"));
            AngleProgressRightPath.Visibility = Visibility.Visible;
            brush.StartPoint = new Point(end, 2.5);
            brush.EndPoint = new Point(181, 2.5);
        }
        else if (ratio < 0 && endX < 178.0)
        {
            var end = Math.Max(endX, 0);
            AngleProgressLeftPath.Data = Geometry.Parse(FormattableString.Invariant(
                $"M181 0H{end + 2.5:F2}C{end + 1.11929:F2} 0 {end:F2} 1.11929 {end:F2} 2.5C{end:F2} 3.88071 {end + 1.11929:F2} 5 {end + 2.5:F2} 5H178L181 0Z"));
            AngleProgressLeftPath.Visibility = Visibility.Visible;
            brush.StartPoint = new Point(end, 2.5);
            brush.EndPoint = new Point(199, 2.5);
        }
        else
        {
            // 0° 附近：仅保留中间三段斜块
            brush.StartPoint = new Point(291, 2.5);
            brush.EndPoint = new Point(181, 2.5);
        }
    }

    /// <summary>创建/复用角度显示条动态渐变画刷（亮红在远端，暗红靠近中心）</summary>
    private LinearGradientBrush EnsureAngleProgressBrush()
    {
        if (_angleProgressBrush != null)
            return _angleProgressBrush;

        _angleProgressBrush = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(291, 2.5),
            EndPoint = new Point(181, 2.5)
        };
        _angleProgressBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#C60E0E"), 0));
        _angleProgressBrush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString("#600707"), 1));

        // 中间三段斜块与左右进度段共用同一画刷，渐变才能连续
        Path?[] redPaths = { AngleProgressRightPath, AngleProgressLeftPath, AngleCenterSlant1, AngleCenterSlant2, AngleCenterSlant3 };
        foreach (var path in redPaths)
        {
            if (path == null) continue;
            path.Fill = _angleProgressBrush;
            path.Stroke = _angleProgressBrush;
        }

        return _angleProgressBrush;
    }

    /// <summary>更新基座温度显示，null 时显示占位符 "--"</summary>
    private void UpdateBaseTemperatureDisplay(sbyte? temperature)
    {
        if (BaseTemperatureText == null) return;
        BaseTemperatureText.Text = temperature.HasValue ? temperature.Value.ToString() : "--";
    }

    /// <summary>
    /// 协议层收到设备信息帧（0x8101 回复或设备主动上报）时触发，可能在后台线程执行。
    /// 仅当前连接的基座设备才更新基座温度显示。
    /// </summary>
    private void OnProtocolDeviceInfoReceived(UsbDeviceInfo device, DeviceInfoResponse info)
    {
        var descriptor = DeviceRegistry.FindByVidPid(device.Vid, device.Pid);
        if (descriptor == null || descriptor.DeviceType != DeviceType.Base
            || !descriptor.IsNormalMode(device.Vid, device.Pid))
            return;

        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.HasShutdownStarted)
            return;

        dispatcher.BeginInvoke(() =>
        {
            if (_connectedBaseDevice == null ||
                !string.Equals(_connectedBaseDevice.DeviceKey, device.DeviceKey, StringComparison.OrdinalIgnoreCase))
                return;

            UpdateBaseTemperatureDisplay(info.BaseTemperature);
        });
    }

    /// <summary>
    /// USB 设备连接事件处理。
    /// 仅处理基座类型且处于正常模式的设备，忽略更新模式设备（由 MainWindow 统一处理）。
    /// </summary>
    private async void OnUsbDeviceConnected(UsbDeviceInfo device)
    {
        // 检查是否为基座设备
        var descriptor = DeviceRegistry.FindByVidPid(device.Vid, device.Pid);
        if (descriptor == null || descriptor.DeviceType != DeviceType.Base)
            return;
        // 更新模式由 MainWindow 统一处理，参数页面忽略
        if (descriptor.IsUpdateMode(device.Vid, device.Pid))
            return;

        Debug.WriteLine($"[BaseControl] 基座串口设备已连接: {device.DeviceKey}");

        // 应用退出时 Dispatcher 会取消尚未执行的派发操作，此时直接跳过，
        // 避免 async void 中抛出未被捕获的 TaskCanceledException。
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher == null || dispatcher.HasShutdownStarted)
            return;

        try
        {
            // 在 UI 线程刷新设备信息。InvokeAsync 返回的内部 Task 需要显式 await，
            // 否则 RefreshDeviceInfoAsync 中的异常会被静默丢弃。
            var refreshTask = await dispatcher.InvokeAsync(RefreshDeviceInfoAsync);
            await refreshTask;
        }
        catch (OperationCanceledException)
        {
            // Dispatcher 关闭导致派发被取消，退出阶段无需处理
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BaseControl] 设备连接后刷新设备信息异常: {ex}");
        }
    }

    /// <summary>
    /// USB 设备断开事件处理。
    /// 仅当断开的设备是当前连接的基座时，才重置界面状态。
    /// </summary>
    private void OnUsbDeviceDisconnected(UsbDeviceInfo device)
    {
        // 无已连接设备时无需处理
        if (_connectedBaseDevice == null) return;

        // 仅处理基座类型设备的断开事件
        var descriptor = DeviceRegistry.FindByVidPid(device.Vid, device.Pid);
        if (descriptor == null || descriptor.DeviceType != DeviceType.Base)
            return;

        Debug.WriteLine($"[BaseControl] 基座串口设备已断开: {device.DeviceKey}");
        // 在 UI 线程更新断开状态
        Application.Current.Dispatcher.Invoke(() =>
        {
            SetDisconnected();
            UpdateConnectionStatusDisplay();
            UpdatePresetDisplay();
            if (NewVersionAvailableBorder != null)
                NewVersionAvailableBorder.Visibility = Visibility.Collapsed;
        });
    }

    // ═══════════════════════════════════════════
    // 预设保存、放弃与弹窗
    // ═══════════════════════════════════════════

    /// <summary>
    /// 放弃当前所有未保存的参数修改，恢复到已应用预设的原始状态。
    /// </summary>
    public void DiscardChanges()
    {
        if (!_isPresetModified || _appliedPresetParameters == null)
            return;

        _isApplyingPreset = true;
        ApplyPresetSnapshot(_appliedPresetParameters);
        // 下发还原后的参数到设备，确保硬件与 UI 同步
        SendBaseParameters();
        SendBaseFfbCurve();
        _isApplyingPreset = false;
        _isPresetModified = false;
        UpdatePresetDisplay();
    }

    /// <summary>
    /// 弹出未保存确认弹窗。
    /// 个人预设提供"保存"，其他预设提供"另存为"；取消则保持当前修改状态。
    /// </summary>
    /// <param name="onSaved">用户选择保存/另存为后的回调（操作完成）</param>
    /// <param name="onCancelled">用户选择取消后的回调（操作取消）</param>
    public void ShowUnsavedDialog(Action? onSaved, Action? onCancelled = null)
    {
        // 无修改时直接执行回调，不弹窗
        if (!_isPresetModified)
        {
            onSaved?.Invoke();
            return;
        }

        // 获取 MainWindow 实例以访问全局弹窗
        var mainWindow = Window.GetWindow(this) as HITAPEX.MainWindow
                          ?? Application.Current.MainWindow as HITAPEX.MainWindow;
        if (mainWindow == null)
        {
            // 无法获取主窗口时，放弃修改并直接回调
            _isPresetModified = false;
            onSaved?.Invoke();
            return;
        }

        var dialog = mainWindow.GlobalDialog;
        dialog.Title = LocalizationService.Instance["Dialog.UnsavedTitle"];
        dialog.ClearButtons();

        // 设置弹窗内容文本
        dialog.DialogContent = new TextBlock
        {
            Text = LocalizationService.Instance["Dialog.UnsavedMessage"],
            FontSize = 22,
            Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        if (_isAppliedPresetPersonal)
        {
            // 个人预设 → 直接覆盖保存
            dialog.AddButton(LocalizationService.Instance["Common.Save"], (_, _) =>
            {
                dialog.Hide();
                TrySaveWithRetry(() => PerformSave(), () => onSaved?.Invoke());
            }, isPrimary: true);
        }
        else
        {
            // 官方/云预设 → 另存为新个人预设
            dialog.AddButton(LocalizationService.Instance["Common.SaveAs"], (_, _) =>
            {
                dialog.Hide();
                SaveAsInternal(onSaved);
            }, isPrimary: true);
        }

        dialog.AddButton(LocalizationService.Instance["Common.Cancel"], (_, _) =>
        {
            dialog.Hide();
            onCancelled?.Invoke();
        }, isPrimary: false);

        dialog.Show();
    }

    /// <summary>将当前 UI 参数覆盖保存到同名个人预设</summary>
    private bool PerformSave()
    {
        var popup = GetPresetListPopup();
        if (App.PresetService == null) return false;

        try
        {
            var personalPresets = App.PresetService.LoadPersonalPresets(DeviceType.Base);
            var target = personalPresets.FirstOrDefault(p => p.Name == _currentPresetName);
            if (target == null) return false;

            target.BaseParameters = CaptureCurrentParameters();
            App.PresetService.SavePersonalPresets(personalPresets, DeviceType.Base);
            popup?.RefreshPersonalPresets(personalPresets);

            _appliedPresetParameters = CaptureCurrentParameters();
            _isPresetModified = false;
            UpdatePresetDisplay();
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BaseControl] 保存预设失败: {ex.Message}");
            return false;
        }
    }

    private void ShowSaveFailedDialog(Action? onRetry)
    {
        if (Window.GetWindow(this) is not HITAPEX.MainWindow mainWindow) return;

        var dialog = mainWindow.GlobalDialog;
        dialog.Title = LocalizationService.Instance["Dialog.SaveFailed"];
        dialog.ShowIcon = true;
        dialog.ClearButtons();

        dialog.DialogContent = new TextBlock
        {
            Text = LocalizationService.Instance["Dialog.SaveFailedMessage"],
            FontSize = 22,
            Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        dialog.AddButton(LocalizationService.Instance["Common.Retry"], (_, _) =>
        {
            dialog.Hide();
            onRetry?.Invoke();
        }, isPrimary: true);

        dialog.AddButton(LocalizationService.Instance["Common.Cancel"], (_, _) =>
        {
            dialog.Hide();
        }, isPrimary: false);

        dialog.Show();
    }

    private void TrySaveWithRetry(Func<bool> saveAction, Action onSuccess)
    {
        if (saveAction())
        {
            onSuccess();
            return;
        }

        ShowSaveFailedDialog(() => TrySaveWithRetry(saveAction, onSuccess));
    }

    private void ShowSuccessToast(string message)
    {
        var rootPanel = (Window.GetWindow(this)?.Content as Panel);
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
        iconCanvas.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M6.13672 12.2886L9.29057 14.8117C9.37527 14.8814 9.47445 14.9314 9.5809 14.9581C9.68735 14.9847 9.79839 14.9872 9.90595 14.9655C10.0145 14.9452 10.1175 14.9016 10.2077 14.8379C10.298 14.7742 10.3735 14.6918 10.429 14.5963L15.3675 6.13477"),
            Stroke = new SolidColorBrush(Color.FromRgb(0x16, 0xC6, 0x42)),
            StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round
        });
        iconCanvas.Children.Add(new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M10.75 20.75C16.2728 20.75 20.75 16.2728 20.75 10.75C20.75 5.22715 16.2728 0.75 10.75 0.75C5.22715 0.75 0.75 5.22715 0.75 10.75C0.75 16.2728 5.22715 20.75 10.75 20.75Z"),
            Stroke = new SolidColorBrush(Color.FromRgb(0x16, 0xC6, 0x42)),
            StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round
        });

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

    /// <summary>
    /// 任意参数修改后的统一入口。
    /// 将预设标记为已修改状态，并刷新预设名称和图标显示。
    /// </summary>
    private void OnParameterModified()
    {
        // 控件未加载、正在同步设备参数或正在应用预设时，不响应参数变化
        if (!IsLoaded || _isApplyingParameters || _isApplyingPreset) return;
        _isPresetModified = true;
        UpdatePresetDisplay();

        // 拖动过程中只更新界面，等拖动结束后再统一下发，避免逐帧刷包
        if (_isSliderDragging)
            return;

        SendBaseParameters();
    }

    /// <summary>滑动结束（松开滑块或鼠标捕获丢失）后统一提交一次基座参数</summary>
    private void CommitBaseParameterChange()
    {
        if (!IsLoaded || _isApplyingParameters || _isApplyingPreset) return;
        _isPresetModified = true;
        UpdatePresetDisplay();
        SendBaseParameters();
    }

    /// <summary>
    /// 为普通百分比滑动条注册 Thumb 拖动开始/结束事件：
    /// 拖动期间只更新界面，松开滑块后统一下发一次参数。
    /// </summary>
    private void InitializeSliderDragCommit()
    {
        Slider[] sliders =
        {
            MaxAngleSlider, MaxLimitAngleSlider,
            MechDampingSlider, MechFrictionSlider, MechInertiaSlider, MechRecenterSlider,
            MaxTorqueSlider, FfbGainSlider, RoadDetailSlider, WheelReturnSpeedSlider,
            GameDampingSlider, GameFrictionSlider, GameInertiaSlider, GameRecenterSlider
        };

        foreach (var slider in sliders)
        {
            slider.AddHandler(Thumb.DragStartedEvent,
                new DragStartedEventHandler(ParameterSlider_DragStarted));
            slider.AddHandler(Thumb.DragCompletedEvent,
                new DragCompletedEventHandler(ParameterSlider_DragCompleted));
        }
    }

    /// <summary>开始拖动滑块：暂停参数下发</summary>
    private void ParameterSlider_DragStarted(object sender, DragStartedEventArgs e)
        => _isSliderDragging = true;

    /// <summary>结束拖动滑块：恢复并统一提交一次参数</summary>
    private void ParameterSlider_DragCompleted(object sender, DragCompletedEventArgs e)
    {
        _isSliderDragging = false;
        CommitBaseParameterChange();
    }

    /// <summary>
    /// 更新预设名称、已更改提示标记、撤回按钮和保存按钮的状态。
    /// 同时根据当前预设类型（设备内置/个人/官方）切换对应的预设类型图标。
    /// </summary>
    private void UpdatePresetDisplay()
    {
        // 判断当前是否为设备内置预设（设备已连接且预设为默认）
        var isDeviceConnected = _connectedBaseDevice != null;
        var isOnboard = _currentPresetName == LocalizationService.Instance["DeviceParam.Default"] && isDeviceConnected;

        // 更新预设名称文本：
        // 1. 设备内置且有设备端预设名 → "设备预设名_Onboard"
        // 2. 设备内置无设备端预设名 → "Onboard"
        // 3. 本地预设 → 直接显示预设名称
        if (PresetNameText != null)
        {
            if (isOnboard && !string.IsNullOrEmpty(_devicePresetName))
                PresetNameText.Text = $"{_devicePresetName}_{LocalizationService.Instance["DeviceParam.Onboard"]}";
            else if (isOnboard)
                PresetNameText.Text = LocalizationService.Instance["DeviceParam.Onboard"];
            else
                PresetNameText.Text = _currentPresetName;
        }

        // 控制"已更改"提示文字的显示/隐藏
        if (ModifiedIndicator != null)
            ModifiedIndicator.Visibility = _isPresetModified ? Visibility.Visible : Visibility.Collapsed;

        PresetInfoGrid?.UpdateLayout();
        if (PresetNameText != null && PresetInfoGrid != null && PresetInfoGrid.ActualWidth > 0
            && PresetNameInnerGrid != null)
        {
            PresetNameText.ClearValue(TextBlock.MaxWidthProperty);
            double leftOffset = PresetNameInnerGrid.TranslatePoint(new Point(0, 0), PresetInfoGrid).X;
            double available = PresetInfoGrid.ActualWidth - leftOffset - 15;

            PresetNameText.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
            double nameW = PresetNameText.DesiredSize.Width;

            double indicatorW = 0;
            if (ModifiedIndicator != null && _isPresetModified)
            {
                ModifiedIndicator.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
                indicatorW = ModifiedIndicator.DesiredSize.Width + 3;
                available += 3;
            }

            if (nameW + indicatorW > available)
                PresetNameText.MaxWidth = Math.Max(0, available - indicatorW);
        }

        // 撤回按钮状态控制：已修改时可用（默认颜色 + 手型光标），未修改时半透明禁用
        if (UndoButtonPath != null)
        {
            if (_isPresetModified)
            {
                // 清除之前设置的半透明 Fill，恢复默认样式
                UndoButtonPath.ClearValue(System.Windows.Shapes.Path.FillProperty);
                UndoButtonPath.Cursor = System.Windows.Input.Cursors.Hand;
            }
            else
            {
                UndoButtonPath.Fill = new SolidColorBrush(Color.FromArgb(0x33, 0xEE, 0xEE, 0xEE));
                UndoButtonPath.Cursor = System.Windows.Input.Cursors.Arrow;
            }
        }

        // 保存按钮状态控制：仅个人预设存在修改时可用
        if (SaveButtonPath != null)
        {
            var isSaveEnabled = _isAppliedPresetPersonal && _isPresetModified;
            if (isSaveEnabled)
            {
                SaveButtonPath.ClearValue(System.Windows.Shapes.Path.FillProperty);
                SaveButtonPath.Cursor = System.Windows.Input.Cursors.Hand;
            }
            else
            {
                SaveButtonPath.Fill = new SolidColorBrush(Color.FromArgb(0x33, 0xEE, 0xEE, 0xEE));
                SaveButtonPath.Cursor = System.Windows.Input.Cursors.Arrow;
            }
        }

        // 导出按钮状态：个人预设与云预设可用，官方预设禁用
        var isExportEnabled = _isAppliedPresetPersonal || IsAppliedPresetCloud();
        if (ExportButtonPath != null)
        {
            if (isExportEnabled)
            {
                ExportButtonPath.ClearValue(System.Windows.Shapes.Path.FillProperty);
                ExportButtonPath.Cursor = System.Windows.Input.Cursors.Hand;
            }
            else
            {
                ExportButtonPath.Fill = new SolidColorBrush(Color.FromArgb(0x33, 0xEE, 0xEE, 0xEE));
                ExportButtonPath.Cursor = System.Windows.Input.Cursors.Arrow;
            }
        }

        // 分享按钮状态：云预设可用（红色），其他预设灰色，但点击仍可弹出提示
        if (ShareButtonPath != null)
        {
            if (IsAppliedPresetCloud())
                ShareButtonPath.ClearValue(System.Windows.Shapes.Path.FillProperty);
            else
                ShareButtonPath.Fill = new SolidColorBrush(Color.FromArgb(0x33, 0xEE, 0xEE, 0xEE));
            ShareButtonPath.Cursor = System.Windows.Input.Cursors.Hand;
        }

        // 根据预设类型切换图标：
        // - 设备内置（Onboard）→ 显示 Onboard 图标，隐藏官方和个人图标
        // - 个人预设 → 显示个人图标，隐藏官方和 Onboard 图标
        // - 官方预设 → 显示官方图标，隐藏个人和 Onboard 图标
        if (isOnboard && isDeviceConnected)
        {
            if (OfficialPresetIcon != null) OfficialPresetIcon.Visibility = Visibility.Collapsed;
            if (PersonalPresetIcon != null) PersonalPresetIcon.Visibility = Visibility.Collapsed;
            if (OnboardPresetIcon != null) OnboardPresetIcon.Visibility = Visibility.Visible;
        }
        else if (_isAppliedPresetPersonal)
        {
            if (OfficialPresetIcon != null) OfficialPresetIcon.Visibility = Visibility.Collapsed;
            if (PersonalPresetIcon != null) PersonalPresetIcon.Visibility = Visibility.Visible;
            if (OnboardPresetIcon != null) OnboardPresetIcon.Visibility = Visibility.Collapsed;
        }
        else
        {
            if (OfficialPresetIcon != null) OfficialPresetIcon.Visibility = Visibility.Visible;
            if (PersonalPresetIcon != null) PersonalPresetIcon.Visibility = Visibility.Collapsed;
            if (OnboardPresetIcon != null) OnboardPresetIcon.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>计算 PresetNameText 的最大宽度：确保已更改贴紧显示，名称过长时截断</summary>
    // ═══════════════════════════════════════════
    // 按钮事件处理
    // ═══════════════════════════════════════════

    /// <summary>
    /// 撤回按钮点击：确认后放弃当前所有未保存的修改。
    /// </summary>
    private void UndoButton_Click(object sender, MouseButtonEventArgs e)
    {
        if (!_isPresetModified || _appliedPresetParameters == null)
            return;

        if (Window.GetWindow(this) is not HITAPEX.MainWindow mainWindow) return;

        var dialog = mainWindow.GlobalDialog;
        dialog.Title = LocalizationService.Instance["Dialog.RevertChanges"];
        dialog.ClearButtons();

        dialog.DialogContent = new TextBlock
        {
            Text = LocalizationService.Instance["Dialog.RevertChangesMessage"],
            FontSize = 22,
            Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        dialog.AddButton(LocalizationService.Instance["Common.Undo"], (_, _) =>
        {
            dialog.Hide();
            DiscardChanges();
        }, isPrimary: true);

        dialog.AddButton(LocalizationService.Instance["Common.Cancel"], (_, _) =>
        {
            dialog.Hide();
        }, isPrimary: false);

        dialog.Show();
    }

    /// <summary>
    /// 保存按钮点击：仅个人预设且存在修改时直接覆盖保存。
    /// </summary>
    private void SaveButton_Click(object sender, MouseButtonEventArgs e)
    {
        if (!_isAppliedPresetPersonal || !_isPresetModified) return;
        TrySaveWithRetry(() => PerformSave(), () =>
        {
            ShowSuccessToast(LocalizationService.Instance["Preset.SaveSuccess"]);
        });
    }

    /// <summary>
    /// 另存为按钮点击：将当前参数另存为一个新的个人预设。
    /// </summary>
    private void SaveAsButton_Click(object sender, MouseButtonEventArgs e)
    {
        SaveAsInternal(null);
    }

    private void SaveAsInternal(Action? onSaved)
    {
        if (App.PresetService == null) return;
        if (Window.GetWindow(this) is not HITAPEX.MainWindow mainWindow) return;

        var personalPresets = App.PresetService.LoadPersonalPresets(DeviceType.Base);
        var existingNames = personalPresets.Select(p => p.Name).ToList();

        var rootPanel = mainWindow.Content as Panel;
        if (rootPanel == null) return;

        var editPopup = new EditPresetPopup { DeviceType = DeviceType.Base };
        rootPanel.Children.Add(editPopup);

        editPopup.EditConfirmed += async (_, edited) =>
        {
            var presetName = edited.Name;
            var newPreset = new PresetItem
            {
                Name = presetName,
                Games = edited.Games,
                BaseParameters = CaptureCurrentParameters(),
                IsPersonal = true,
                DeviceType = DeviceType.Base,
                DeviceName = _deviceModel,
                SyncToCloud = edited.SyncToCloud,
                CloudDocumentId = edited.CloudDocumentId
            };

            var currentPersonal = App.PresetService.LoadPersonalPresets(DeviceType.Base);
            currentPersonal.Add(newPreset);

            // 勾选"同步至云端" → 创建云端预设（新预设无 documentId，走新增），返回的 documentId 写回本地一并保存
            if (newPreset.SyncToCloud)
                await PresetCloudSyncHelper.SyncToCloudAsync(newPreset);

            App.PresetService.SavePersonalPresets(currentPersonal, DeviceType.Base);

            var popup = GetPresetListPopup();
            popup?.RefreshPersonalPresets(currentPersonal);

            _appliedPresetParameters = CaptureCurrentParameters();
            _currentPresetName = presetName;
            _isAppliedPresetPersonal = true;
            _isPresetModified = false;
            UpdatePresetDisplay();

            if (rootPanel.Children.Contains(editPopup))
                rootPanel.Children.Remove(editPopup);

            onSaved?.Invoke();
        };

        editPopup.EditCancelled += (_, _) =>
        {
            if (rootPanel.Children.Contains(editPopup))
                rootPanel.Children.Remove(editPopup);
            onSaved?.Invoke();
        };

        editPopup.BeginSaveAs(existingNames);
        editPopup.Show();
    }

    /// <summary>
    /// 导出按钮点击：个人预设与云预设均可导出（官方预设不可）。
    /// </summary>
    private void ExportButton_Click(object sender, MouseButtonEventArgs e)
    {
        if (!_isAppliedPresetPersonal && !IsAppliedPresetCloud()) return;

        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = LocalizationService.Instance["Preset.ExportPreset"],
            Filter = LocalizationService.Instance["Preset.PresetFileFilter"],
            DefaultExt = ".json",
            FileName = _currentPresetName == LocalizationService.Instance["DeviceParam.Default"]
                ? "base_preset" : _currentPresetName
        };

        if (dlg.ShowDialog() != true || App.PresetService == null) return;

        var fileName = dlg.FileName;
        TryExportWithRetry(fileName);
    }

    private void TryExportWithRetry(string fileName)
    {
        if (PerformExport(fileName))
        {
            ShowSuccessToast(LocalizationService.Instance["Preset.ExportSuccess"]);
            return;
        }

        ShowExportFailedDialog(() => TryExportWithRetry(fileName));
    }

    private bool PerformExport(string fileName)
    {
        try
        {
            var snapshot = _appliedPresetParameters ?? CaptureCurrentParameters();
            // 游戏列表与设备名称：个人预设从本地取，云预设从弹窗的云预设列表取，都取不到则回退当前设备
            var source = App.PresetService?.LoadPersonalPresets(DeviceType.Base)
                .FirstOrDefault(p => string.Equals(p.Name, _currentPresetName, StringComparison.OrdinalIgnoreCase))
                ?? GetPresetListPopup()?.FindPreset(_currentPresetName);
            var exportItem = new PresetItem
            {
                Name = _currentPresetName,
                Games = source?.Games ?? [],
                BaseParameters = snapshot,
                IsPersonal = true,
                DeviceType = DeviceType.Base,
                DeviceName = string.IsNullOrEmpty(source?.DeviceName) ? _deviceModel : source.DeviceName
            };
            App.PresetService!.ExportPreset(exportItem, fileName);
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[BaseControl] 导出预设失败: {ex.Message}");
            return false;
        }
    }

    private void ShowExportFailedDialog(Action? onRetry)
    {
        if (Window.GetWindow(this) is not HITAPEX.MainWindow mainWindow) return;

        var dialog = mainWindow.GlobalDialog;
        dialog.Title = LocalizationService.Instance["Preset.ExportFailed"];
        dialog.ShowIcon = true;
        dialog.ClearButtons();

        dialog.DialogContent = new TextBlock
        {
            Text = LocalizationService.Instance["Preset.ExportFailedMessage"],
            FontSize = 22,
            Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };

        dialog.AddButton(LocalizationService.Instance["Common.Retry"], (_, _) =>
        {
            dialog.Hide();
            onRetry?.Invoke();
        }, isPrimary: true);

        dialog.AddButton(LocalizationService.Instance["Common.Cancel"], (_, _) =>
        {
            dialog.Hide();
        }, isPrimary: false);

        dialog.Show();
    }

    // ═══════════════════════════════════════════════
    //  分享（仅云预设可用）
    // ═══════════════════════════════════════════════

    /// <summary>
    /// 分享按钮点击：云预设 → 弹出分享码弹窗；官方/个人预设 → 提示仅云预设可分享。
    /// </summary>
    private void ShareButton_Click(object sender, MouseButtonEventArgs e)
    {
        if (IsAppliedPresetCloud())
        {
            var code = GetPresetListPopup()?.FindCloudPreset(_currentPresetName)?.ShareCode;
            if (string.IsNullOrEmpty(code))
            {
                // 兜底：云预设缺少分享码（可能版本较旧），提示重新同步
                ShowCloudShareHint(LocalizationService.Instance["Preset.ShareCodeMissing"]);
                return;
            }
            ShowShareCodeDialog(code);
        }
        else
        {
            ShowCloudShareHint(LocalizationService.Instance["Preset.ShareCloudOnlyMessage"]);
        }
    }

    /// <summary>显示分享功能相关提示弹窗（仅云可分享 / 分享码缺失兜底）</summary>
    private void ShowCloudShareHint(string message)
    {
        if (Window.GetWindow(this) is not MainWindow mainWindow) return;

        var dialog = mainWindow.GlobalDialog;
        dialog.Title = LocalizationService.Instance["Preset.ShareCloudOnlyTitle"];
        dialog.ShowIcon = true;
        dialog.ClearButtons();
        dialog.DialogContent = new TextBlock
        {
            Text = message,
            FontSize = 22,
            Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        dialog.AddButton(LocalizationService.Instance["Common.Confirm"], (_, _) => dialog.Hide(), isPrimary: true);
        dialog.Show();
    }

    /// <summary>显示云预设分享码弹窗（5-5 分组展示），提供复制按钮</summary>
    private void ShowShareCodeDialog(string code)
    {
        if (Window.GetWindow(this) is not MainWindow mainWindow) return;

        var dialog = mainWindow.GlobalDialog;
        dialog.Title = LocalizationService.Instance["Preset.ShareTitle"];
        dialog.ShowIcon = false;
        dialog.ShowCloseButton = false;
        dialog.ClearButtons();

        // 分享码原样展示（10 位，不带分隔符），复制时也是原始码
        var displayCode = code;
        var panel = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        panel.Children.Add(new TextBlock
        {
            Text = LocalizationService.Instance["Preset.ShareCodeMessage"],
            FontSize = 18,
            Foreground = new SolidColorBrush(Color.FromArgb(0xCC, 0xEE, 0xEE, 0xEE)),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        panel.Children.Add(new TextBlock
        {
            Text = displayCode,
            FontSize = 44,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 14, 0, 0)
        });
        dialog.DialogContent = panel;

        dialog.AddButton(LocalizationService.Instance["Common.Copy"], (_, _) =>
        {
            try
            {
                Clipboard.SetText(code);
                dialog.Hide();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[BaseControl] 复制分享码失败: {ex.Message}");
            }
        }, isPrimary: true);

        dialog.AddButton(LocalizationService.Instance["Common.Cancel"], (_, _) => dialog.Hide(), isPrimary: false);

        dialog.Show();
    }

    /// <summary>获取当前设备类型对应的预设列表弹窗（含云预设列表数据）</summary>
    private PresetListPopup? GetPresetListPopup()
    {
        if (Window.GetWindow(this) is MainWindow mainWindow)
            return mainWindow.GetPresetListPopup(Models.Usb.DeviceType.Base);
        return null;
    }

    /// <summary>
    /// 当前应用的是否为云端预设（而非本地个人/官方预设）。
    /// 必须先排除个人预设：云端预设与本地个人预设可能同名，应用个人副本时不应启用分享等云功能。
    /// </summary>
    private bool IsAppliedPresetCloud()
        => !_isAppliedPresetPersonal
           && _currentPresetName != null
           && GetPresetListPopup()?.IsCloudPreset(_currentPresetName) == true;

    /// <summary>
    /// 预设列表按钮点击：打开预设选择弹窗。
    /// 用户可以从弹窗中选择官方或个人的基座预设进行应用。
    /// </summary>
    private void PresetListButton_Click(object sender, MouseButtonEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow mainWindow)
        {
            var popup = mainWindow.ShowPresetListPopup(Models.Usb.DeviceType.Base);
            // 先取消之前的订阅，再重新订阅，避免重复触发
            popup.PresetApplied -= OnPresetApplied;
            popup.PresetApplied += OnPresetApplied;
        }
    }

    /// <summary>
    /// 预设应用事件处理：当用户在弹窗中选择并应用一个预设后，
    /// 将预设参数下发到设备并记录当前预设状态。
    /// </summary>
    private void OnPresetApplied(object? sender, PresetItem preset)
    {
        if (preset.BaseParameters == null) return;

        if (_isPresetModified)
            ShowUnsavedDialog(() => ApplyPreset(preset), () => ApplyPreset(preset));
        else
            ApplyPreset(preset);
    }

    /// <summary>应用基座预设：同步 UI、下发 0x2101 参数与预设名称</summary>
    private void ApplyPreset(PresetItem preset)
    {
        _isApplyingPreset = true;
        ApplyPresetSnapshot(preset.BaseParameters!);
        SendBaseParameters();
        SendBaseFfbCurve();
        _isApplyingPreset = false;

        _appliedPresetParameters = preset.BaseParameters;
        _currentPresetName = preset.Name;
        _isAppliedPresetPersonal = preset.IsPersonal;
        _isPresetModified = false;
        UpdatePresetDisplay();

        SendPresetName(preset.Name);
        Debug.WriteLine($"[BaseControl] 预设已应用: {preset.Name}");
    }

    /// <summary>
    /// 操作按钮区域尺寸变化时动态重新绘制按钮背景形状，
    /// 确保圆角矩形路径与按钮容器宽度保持一致。
    /// </summary>
    private void ActionButton_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is not Grid grid) return;
        var w = grid.ActualWidth;
        if (w <= 0) return;
        // 查找 Canvas 中的 Path 元素并动态更新其几何路径
        if (grid.Children.OfType<Canvas>().FirstOrDefault()?.Children.OfType<Path>().FirstOrDefault() is { } path)
        {
            path.Width = w;
            // 动态生成圆角矩形路径：左上圆角 5px，右上圆角 5px，底部直角
            path.Data = Geometry.Parse($"M{w},5 H11 L5,11 V42 H5.32 H{w - 6} L{w},36 V5 Z");
        }
    }

    // ═══════════════════════════════════════════
    // 选项卡切换
    // ═══════════════════════════════════════════

    /// <summary>
    /// 转向角预设按钮选中：把最大转向角滑块切换到按钮对应的角度（360 / 540 / 900 / 1080）。
    /// </summary>
    private void AnglePreset_Checked(object sender, RoutedEventArgs e)
    {
        if (_isSyncingAnglePreset)
            return;

        if (sender is FrameworkElement { Tag: string value } && double.TryParse(value, out var angle))
            MaxAngleSlider.Value = angle;
    }

    /// <summary>
    /// 最大转向角滑块变化：同步刷新实际转向角显示条两侧的刻度文本，并同步预设按钮的选中状态。
    /// </summary>
    private void MaxAngleSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateMaxLimitAngleRange();
        UpdateAngleScaleLabels();
        SyncAnglePresetSelection();
        UpdateMaxAngleInputText();
        // 最大转向角变化后，按新的半量程重新换算并刷新实际转向角与显示条
        UpdateActualAngleDisplay();
        OnParameterModified();
    }

    /// <summary>
    /// 硬锁限位角的上限跟随最大转向角，超过上限时一并把数值写回。
    /// 仅改 Maximum 不够：滑块拖动使用的是当前值，一旦 Maximum 变化触发强制转换，
    /// XAML 里声明的初始值会重新生效，导致数值先跳回初始值再跟随。
    /// </summary>
    private void UpdateMaxLimitAngleRange()
    {
        if (MaxAngleSlider == null || MaxLimitAngleSlider == null)
            return;

        var maxAngle = MaxAngleSlider.Value;
        MaxLimitAngleSlider.Maximum = maxAngle;
        MaxLimitAngleSlider.Value = Math.Min(MaxLimitAngleSlider.Value, maxAngle);
    }

    /// <summary>最大转向角数值框：按回车提交输入。</summary>
    private void MaxAngleInput_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        CommitMaxAngleInput();
        e.Handled = true;
    }

    /// <summary>最大转向角数值框：失去焦点时提交输入。</summary>
    private void MaxAngleInput_LostFocus(object sender, RoutedEventArgs e)
    {
        CommitMaxAngleInput();
    }

    /// <summary>
    /// 提交手动输入的数值：超出滑块范围时夹紧，允许 1° 精度（拖动滑块仍按 10° 吸附）；
    /// 无法解析时恢复为当前值。
    /// </summary>
    private void CommitMaxAngleInput()
    {
        if (MaxAngleInput == null || MaxAngleSlider == null)
            return;

        var text = MaxAngleInput.Text.Trim().TrimEnd('°');
        if (double.TryParse(text, out var angle))
        {
            angle = Math.Clamp(angle, MaxAngleSlider.Minimum, MaxAngleSlider.Maximum);
            MaxAngleSlider.Value = Math.Round(angle);
        }

        UpdateMaxAngleInputText();
    }

    /// <summary>把最大转向角滑块当前值同步到数值框。</summary>
    private void UpdateMaxAngleInputText()
    {
        if (MaxAngleInput == null || MaxAngleSlider == null)
            return;

        var text = MaxAngleSlider.Value.ToString("F0");
        if (MaxAngleInput.Text != text)
            MaxAngleInput.Text = text;
    }

    // ═══════════════════════════════════════════
    // 力反馈映射曲线弹窗
    // ═══════════════════════════════════════════

    private FfbCurvePopup? _ffbCurvePopup;

    /// <summary>力反馈映射曲线控制点 X（0-100，当前仅界面保存，待协议下发）</summary>
    private readonly int[] _ffbCurveXs = { 20, 40, 60, 80, 100 };

    /// <summary>力反馈映射曲线控制点 Y（0-100，当前仅界面保存，待协议下发）</summary>
    private readonly int[] _ffbCurveYs = { 20, 40, 60, 80, 100 };

    /// <summary>
    /// 点击力反馈映射曲线区域：打开曲线调节弹窗。
    /// </summary>
    private void FfbCurveBorder_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (Window.GetWindow(this) is not MainWindow mainWindow)
            return;

        if (mainWindow.Content is not Panel rootPanel)
            return;

        if (_ffbCurvePopup == null)
        {
            var popup = new FfbCurvePopup();
            popup.Confirmed += (_, _) =>
            {
                Array.Copy(popup.Xs, _ffbCurveXs, _ffbCurveXs.Length);
                Array.Copy(popup.Ys, _ffbCurveYs, _ffbCurveYs.Length);
                RemoveFfbCurvePopup(rootPanel);

                if (!IsLoaded || _isApplyingParameters || _isApplyingPreset)
                    return;

                _isPresetModified = true;
                UpdatePresetDisplay();
                SendBaseFfbCurve();
            };
            popup.Cancelled += (_, _) => RemoveFfbCurvePopup(rootPanel);
            _ffbCurvePopup = popup;
        }

        if (_ffbCurvePopup.Parent == null)
        {
            _ffbCurvePopup.LoadCurve(_ffbCurveXs, _ffbCurveYs);
            rootPanel.Children.Add(_ffbCurvePopup);
            _ffbCurvePopup.Show();
        }
    }

    private void RemoveFfbCurvePopup(Panel rootPanel)
    {
        if (_ffbCurvePopup != null && rootPanel.Children.Contains(_ffbCurvePopup))
            rootPanel.Children.Remove(_ffbCurvePopup);
    }

    /// <summary>
    /// 让四个转向角预设按钮的选中状态跟随滑块当前值（数值不等于任何预设时全部取消选中）。
    /// </summary>
    private void SyncAnglePresetSelection()
    {
        if (AnglePreset360 == null || AnglePreset540 == null || AnglePreset900 == null || AnglePreset1080 == null)
            return;

        _isSyncingAnglePreset = true;
        var current = MaxAngleSlider.Value;
        AnglePreset360.IsChecked = Math.Abs(current - 360) < 0.5;
        AnglePreset540.IsChecked = Math.Abs(current - 540) < 0.5;
        AnglePreset900.IsChecked = Math.Abs(current - 900) < 0.5;
        AnglePreset1080.IsChecked = Math.Abs(current - 1080) < 0.5;
        _isSyncingAnglePreset = false;
    }

    // ═══════════════════════════════════════════
    // 最大扭矩（百分比 → Nm 换算）
    // ═══════════════════════════════════════════

    /// <summary>未识别型号时使用的默认满量程扭矩（Nm）</summary>
    private const double DefaultMaxTorqueFullScaleNm = 10;

    /// <summary>当前基座的满量程扭矩（Nm），连接设备后按型号刷新</summary>
    private double _maxTorqueFullScaleNm = DefaultMaxTorqueFullScaleNm;

    /// <summary>
    /// 按型号刷新满量程扭矩：传入 0 或未识别型号时回退默认值，并立即重算 Nm 显示。
    /// </summary>
    private void ApplyMaxTorqueFullScale(double nm)
    {
        _maxTorqueFullScaleNm = nm > 0 ? nm : DefaultMaxTorqueFullScaleNm;

        // 安全模式下最大扭矩固定为 2Nm，满量程变化时按新量程重算百分比
        if (SafeModeToggle?.IsChecked == true)
            ApplySafeModeFixedValues();
        else
            UpdateMaxTorqueNm(MaxTorqueSlider.Value);
    }

    /// <summary>
    /// 安全模式下拦截滑动条鼠标按下，避免弹窗期间滑块继续被拖动。
    /// </summary>
    private void SafeModeSlider_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_isApplyingSafeModeValues || _isApplyingParameters || !IsLoaded)
            return;

        if (SafeModeToggle?.IsChecked != true)
            return;

        // 阻止 Slider/Thumb 进入拖动状态，仅触发高扭矩确认
        e.Handled = true;
        RequestHighTorqueModeFromSlider();
    }

    /// <summary>
    /// 最大扭矩滑动时同步刷新数值左侧的 Nm 显示。
    /// </summary>
    private void MaxTorqueSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        UpdateMaxTorqueNm(e.NewValue);

        // 程序化应用安全模式固定值时不再触发高扭矩确认
        if (_isApplyingSafeModeValues || _isApplyingParameters || !IsLoaded)
            return;

        if (SafeModeToggle?.IsChecked == true)
        {
            // 安全模式下数值不允许改变：先恢复固定值，再弹出高扭矩确认
            ApplySafeModeFixedValues();
            RequestHighTorqueModeFromSlider();
            return;
        }

        OnParameterModified();
    }

    /// <summary>
    /// 回盘速度滑动条变化：安全模式下尝试调整时先恢复固定值，再请求切换到高扭矩模式。
    /// </summary>
    private void WheelReturnSpeedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isApplyingSafeModeValues || _isApplyingParameters || !IsLoaded)
            return;

        if (SafeModeToggle?.IsChecked == true)
        {
            ApplySafeModeFixedValues();
            RequestHighTorqueModeFromSlider();
            return;
        }

        OnParameterModified();
    }

    /// <summary>
    /// 按百分比换算扭矩值：整数时省略小数（如 5 Nm），否则保留一位（如 5.5 Nm）。
    /// </summary>
    private void UpdateMaxTorqueNm(double percent)
    {
        if (MaxTorqueNmText == null)
            return;

        MaxTorqueNmText.Text = $"{percent / 100 * _maxTorqueFullScaleNm:0.#} Nm";
    }

    // ═══════════════════════════════════════════
    // 档位化滑动条（力反馈平滑度 / 扭矩变化率 0-10 档，换挡震动 0-5 档）
    // ═══════════════════════════════════════════

    /// <summary>力反馈平滑度 / 扭矩变化率（0-10 档）各档位的进度末端 X 坐标</summary>
    private static readonly double[] TenLevelFillEnds =
        { 0, 33.6917, 66.3927, 99.0936, 132.785, 166.477, 200.169, 233.861, 266.562, 299.263, 328 };

    /// <summary>换挡震动（0-5 档）各档位的进度末端 X 坐标，轨道从 x=10 开始</summary>
    private static readonly double[] FiveLevelFillEnds =
        { 10, 77, 143, 209, 275, 339 };

    /// <summary>滑块中心相对进度末端的左移量</summary>
    private const double SteppedThumbCenterOffset = 3;

    /// <summary>单根档位化滑动条在模板内的可视元素</summary>
    private sealed class SteppedSliderVisuals
    {
        public required Canvas ProgressCanvas { get; init; }
        public required Canvas Thumb { get; init; }
        public required LinearGradientBrush Brush { get; init; }
        public required double[] FillEnds { get; init; }
    }

    /// <summary>滑动条实例与对应模板元素的映射，支持多根同款滑动条各自维护进度</summary>
    private readonly Dictionary<Slider, SteppedSliderVisuals> _steppedVisuals = new();

    /// <summary>当前正在拖拽的档位化滑动条</summary>
    private Slider? _draggingSteppedSlider;

    /// <summary>
    /// 初始化所有档位化滑动条：取出模板元素，并为每根滑动条创建独立的进度渐变色刷。
    /// </summary>
    private void InitializeSteppedSliders()
    {
        InitializeSteppedSlider(FfbSmoothingSlider, TenLevelFillEnds);
        InitializeSteppedSlider(TorqueChangeRateSlider, TenLevelFillEnds);
        InitializeSteppedSlider(GearShiftVibrationSlider, FiveLevelFillEnds);
        InitializeSteppedSlider(SpeedSlider, FiveLevelFillEnds);
    }

    private void InitializeSteppedSlider(Slider slider, double[] fillEnds)
    {
        // 档位化滑动条使用自定义拖拽逻辑，需要自行处理松开鼠标/失去捕获后的提交
        slider.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent,
            new MouseButtonEventHandler(SteppedSlider_MouseLeftButtonUp), true);
        slider.LostMouseCapture += SteppedSlider_LostMouseCapture;

        slider.ApplyTemplate();

        if (slider.Template.FindName("SteppedProgressCanvas", slider) is not Canvas progressCanvas ||
            slider.Template.FindName("SteppedThumb", slider) is not Canvas thumb)
            return;

        // 每根滑动条独立的渐变色刷：起止点随进度末端变化，使填充区域始终显示完整的红色渐变
        var brush = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(fillEnds[^1], 2.5),
            EndPoint = new Point(fillEnds[0], 2.5)
        };
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0xC6, 0x0E, 0x0E), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x60, 0x07, 0x07), 1));

        foreach (var child in progressCanvas.Children)
        {
            if (child is not Path path)
                continue;

            // 填充与描边共用同一渐变色刷（0.4 描边覆盖路径边缘的抗锯齿，避免底层白色轨道透出）
            path.Fill = brush;
            path.Stroke = brush;
            path.StrokeThickness = 0.4;
        }

        _steppedVisuals[slider] = new SteppedSliderVisuals
        {
            ProgressCanvas = progressCanvas,
            Thumb = thumb,
            Brush = brush,
            FillEnds = fillEnds
        };
        UpdateSteppedSlider(slider);
    }

    /// <summary>
    /// 把滑块数值换算为档位索引（0 ~ 档位总数-1），与滑块的 Minimum 解耦。
    /// </summary>
    private static int GetSteppedIndex(Slider slider, double value)
    {
        return (int)Math.Round(value - slider.Minimum);
    }

    /// <summary>
    /// 档位变化：刷新滑块位置与红色进度段。
    /// </summary>
    private void SteppedSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (sender is Slider slider)
            UpdateSteppedSlider(slider);

        OnParameterModified();
    }

    /// <summary>
    /// 按下鼠标：按点击位置吸附到最近的档位并开始拖动。
    /// </summary>
    private void SteppedSlider_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Slider slider)
            return;

        _draggingSteppedSlider = slider;
        _isSliderDragging = true;
        slider.CaptureMouse();
        SetSteppedFromPosition(slider, e.GetPosition(slider).X);
        e.Handled = true;
    }

    /// <summary>
    /// 拖拽移动：跟随鼠标位置吸附到最近的档位，松开后结束拖动。
    /// </summary>
    private void SteppedSlider_MouseMove(object sender, MouseEventArgs e)
    {
        if (sender is not Slider slider || !ReferenceEquals(_draggingSteppedSlider, slider))
            return;

        if (e.LeftButton != MouseButtonState.Pressed)
        {
            EndSteppedSliderDrag(slider);
            return;
        }

        SetSteppedFromPosition(slider, e.GetPosition(slider).X);
    }

    /// <summary>档位化滑动条：松开鼠标后结束拖动并统一提交一次参数</summary>
    private void SteppedSlider_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is Slider slider)
            EndSteppedSliderDrag(slider);
    }

    /// <summary>档位化滑动条：鼠标捕获丢失（如窗口失焦）时兜底结束拖动</summary>
    private void SteppedSlider_LostMouseCapture(object sender, MouseEventArgs e)
    {
        if (sender is Slider slider && ReferenceEquals(_draggingSteppedSlider, slider))
            EndSteppedSliderDrag(slider);
    }

    /// <summary>结束档位化滑动条拖动：恢复下发并提交一次完整参数</summary>
    private void EndSteppedSliderDrag(Slider slider)
    {
        if (!ReferenceEquals(_draggingSteppedSlider, slider))
            return;

        // 先清状态再释放捕获，避免 LostMouseCapture 重入重复提交
        _draggingSteppedSlider = null;
        _isSliderDragging = false;
        if (slider.IsMouseCaptured)
            slider.ReleaseMouseCapture();

        CommitBaseParameterChange();
    }

    /// <summary>
    /// 滑块中心 X 坐标：由进度末端统一推导（首位档在最左、末位档在最右），避免两套坐标各自维护导致错位。
    /// </summary>
    private static double GetSteppedThumbCenter(double[] fillEnds, int index)
    {
        var last = fillEnds.Length - 1;

        if (index <= 0)
            return fillEnds[0];

        if (index >= last)
            return fillEnds[last];

        return fillEnds[index] - SteppedThumbCenterOffset;
    }

    /// <summary>
    /// 把鼠标横坐标吸附到最近的档位，并按滑块当前 Minimum 换算成实际数值。
    /// </summary>
    private void SetSteppedFromPosition(Slider slider, double x)
    {
        if (!_steppedVisuals.TryGetValue(slider, out var visuals))
            return;

        var fillEnds = visuals.FillEnds;
        var nearest = 0;
        var best = double.MaxValue;

        for (var i = 0; i < fillEnds.Length; i++)
        {
            var distance = Math.Abs(x - GetSteppedThumbCenter(fillEnds, i));
            if (distance >= best)
                continue;

            best = distance;
            nearest = i;
        }

        slider.Value = nearest + slider.Minimum;
    }

    /// <summary>
    /// 按档位索引刷新滑动条：定位红色三角滑块，并按 Tag（档位索引阈值）依次显示红色进度段
    /// （首个档位无进度，末位档覆盖整个轨道）。
    /// </summary>
    private void UpdateSteppedSlider(Slider slider)
    {
        if (!_steppedVisuals.TryGetValue(slider, out var visuals))
            return;

        var index = Math.Clamp(GetSteppedIndex(slider, slider.Value), 0, visuals.FillEnds.Length - 1);

        Canvas.SetLeft(visuals.Thumb, GetSteppedThumbCenter(visuals.FillEnds, index) - visuals.Thumb.Width / 2);

        // 渐变始终覆盖当前整段进度：右端为进度末端，左端为轨道起点
        visuals.Brush.StartPoint = new Point(visuals.FillEnds[index], 2.5);
        visuals.Brush.EndPoint = new Point(visuals.FillEnds[0], 2.5);

        foreach (var child in visuals.ProgressCanvas.Children)
        {
            if (child is Path { Tag: string tag } path && int.TryParse(tag, out var startIndex))
                path.Visibility = index >= startIndex ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// <summary>
    /// 按最大转向角更新角度显示条刻度：左右两侧均显示最大转向角的一半（仅数字，不带正负号）。
    /// </summary>
    private void UpdateAngleScaleLabels()
    {
        if (AngleMinText == null || AngleMaxText == null || MaxAngleSlider == null)
            return;

        var halfAngle = MaxAngleSlider.Value / 2;
        AngleMinText.Text = $"{halfAngle:F0}°";
        AngleMaxText.Text = $"{halfAngle:F0}°";
    }

    /// <summary>
    /// 下拉展开层底板：按实际宽高重建单一斜切几何，
    /// 保证右侧斜角与主体连成整体（展开层宽高随下拉条目变化，不能用固定坐标）。
    /// </summary>
    private void ComboBoxPopupBackground_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is not Grid root || root.Children.Count == 0 ||
            root.Children[0] is not Path background)
            return;

        var width = root.ActualWidth;
        var height = root.ActualHeight;
        if (width <= 12 || height <= 12)
            return;

        background.Data = Geometry.Parse(FormattableString.Invariant(
            $"M0 11H{width - 6:F2}L{width:F2} 5V{height - 6:F2}L{width - 6:F2} {height:F2}H0V11Z"));
    }

    /// <summary>
    /// 基础设置 / 进阶设置 / 屏幕设置 / 其他设置 选项卡切换。
    /// 根据选中项显示对应的内容面板（XAML 初始化期间面板可能尚未创建，故先判空）。
    /// </summary>
    private void SectionTab_Checked(object sender, RoutedEventArgs e)
    {
        if (BasicContentPanel == null || AdvancedContentPanel == null ||
            ScreenContentPanel == null || OtherContentPanel == null)
            return;

        BasicContentPanel.Visibility = Visibility.Collapsed;
        AdvancedContentPanel.Visibility = Visibility.Collapsed;
        ScreenContentPanel.Visibility = Visibility.Collapsed;
        OtherContentPanel.Visibility = Visibility.Collapsed;

        var targetPanel = BasicTab?.IsChecked == true ? BasicContentPanel
            : AdvancedTab?.IsChecked == true ? AdvancedContentPanel
            : ScreenTab?.IsChecked == true ? ScreenContentPanel
            : OtherTab?.IsChecked == true ? OtherContentPanel
            : BasicContentPanel;

        // 淡入过渡，与设置界面的选项卡切换效果保持一致
        targetPanel.Visibility = Visibility.Visible;
        targetPanel.Opacity = 0;
        (Resources["FadeInStoryboard"] as Storyboard)?.Begin(targetPanel);
    }

    // ═══════════════════════════════════════════
    // 工作模式确认
    // ═══════════════════════════════════════════

    /// <summary>安全模式固定的最大扭矩（Nm）</summary>
    private const double SafeModeMaxTorqueNm = 2.0;

    /// <summary>安全模式固定的回盘速度（百分比）</summary>
    private const double SafeModeWheelReturnSpeed = 20.0;

    /// <summary>正在程序化应用安全模式固定值，屏蔽滑动条的值变更确认</summary>
    private bool _isApplyingSafeModeValues;

    /// <summary>高扭矩确认弹窗是否已显示，避免拖拽滑动条时重复弹窗</summary>
    private bool _isHighTorqueConfirmDialogVisible;

    /// <summary>程序化切换到高扭矩模式时屏蔽 Checked 弹窗</summary>
    private bool _suppressHighTorqueToggleDialog;

    /// <summary>
    /// 切换到高扭矩模式时弹出安全确认弹窗。
    /// 用户取消时回退到安全模式；勾选“不再提示”并确认后，后续切换不再弹出。
    /// </summary>
    private void HighTorqueToggle_Checked(object sender, RoutedEventArgs e)
    {
        // 初始化、程序化赋值或从设备同步参数时不弹窗，避免页面加载时误触发
        if (!IsLoaded || _isApplyingParameters || _suppressHighTorqueToggleDialog)
            return;

        ShowHighTorqueConfirmDialog(
            onConfirmed: OnParameterModified,
            onCancelled: () =>
            {
                SafeModeToggle.IsChecked = true;
                ApplySafeModeFixedValues();
            });
    }

    /// <summary>
    /// 切回安全模式时，将最大扭矩与回盘速度恢复为安全模式固定值。
    /// </summary>
    private void SafeModeToggle_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded || _isApplyingParameters)
            return;

        ApplySafeModeFixedValues();
        // 固定值由 _isApplyingSafeModeValues 屏蔽了滑动条回写，这里显式下发一次完整参数
        OnParameterModified();
    }

    /// <summary>
    /// 安全模式下尝试调整最大扭矩或回盘速度时，请求切换到高扭矩模式。
    /// 确认后保留用户拖动到的数值并解锁；取消则恢复到安全模式固定值。
    /// </summary>
    private void RequestHighTorqueModeFromSlider()
    {
        ShowHighTorqueConfirmDialog(
            onConfirmed: () =>
            {
                EnableHighTorqueModeWithoutDialog();
                OnParameterModified();
            },
            onCancelled: ApplySafeModeFixedValues);
    }

    /// <summary>
    /// 将最大扭矩固定为 2Nm、回盘速度固定为 20%。
    /// </summary>
    private void ApplySafeModeFixedValues()
    {
        _isApplyingSafeModeValues = true;
        try
        {
            MaxTorqueSlider.Value = Math.Clamp(
                SafeModeMaxTorqueNm / _maxTorqueFullScaleNm * 100.0, 0, 100);
            UpdateMaxTorqueNm(MaxTorqueSlider.Value);
            WheelReturnSpeedSlider.Value = SafeModeWheelReturnSpeed;
        }
        finally
        {
            _isApplyingSafeModeValues = false;
        }
    }

    /// <summary>
    /// 程序化切换到高扭矩模式，不触发高扭矩勾选弹窗。
    /// </summary>
    private void EnableHighTorqueModeWithoutDialog()
    {
        _suppressHighTorqueToggleDialog = true;
        try
        {
            HighTorqueToggle.IsChecked = true;
        }
        finally
        {
            _suppressHighTorqueToggleDialog = false;
        }
    }

    /// <summary>
    /// 显示高扭矩模式安全确认弹窗；已勾选“不再提示”时直接执行确认逻辑。
    /// </summary>
    private void ShowHighTorqueConfirmDialog(Action onConfirmed, Action onCancelled)
    {
        if (Properties.Settings.Default.HighTorqueWarningDontShowAgain)
        {
            onConfirmed();
            return;
        }

        if (Window.GetWindow(this) is not MainWindow mainWindow)
        {
            onConfirmed();
            return;
        }

        // 拖拽滑动条会连续触发 ValueChanged，弹窗显示期间只处理一次
        if (_isHighTorqueConfirmDialogVisible)
            return;

        _isHighTorqueConfirmDialogVisible = true;

        var dialog = mainWindow.GlobalDialog;
        dialog.Title = LocalizationService.Instance["BaseParam.HighTorqueWarningTitle"];
        dialog.ShowIcon = false;
        dialog.ShowCloseButton = false;
        dialog.ClearButtons();

        // “不再提示”勾选框复用全局 CheckBoxStyle（与系统设置中的软件设置勾选框一致）
        var dontShowAgain = new CheckBox
        {
            Content = LocalizationService.Instance["BaseParam.HighTorqueDontShowAgain"],
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 10, 0, 0)
        };
        if (Application.Current.TryFindResource("CheckBoxStyle") is Style checkBoxStyle)
            dontShowAgain.Style = checkBoxStyle;

        var contentPanel = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        contentPanel.Children.Add(new TextBlock
        {
            Text = LocalizationService.Instance["BaseParam.HighTorqueWarningMessage"],
            FontSize = 22,
            LineHeight = 32,
            Foreground = new SolidColorBrush(Color.FromRgb(238, 238, 238)),
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center
        });
        contentPanel.Children.Add(dontShowAgain);
        dialog.DialogContent = contentPanel;

        dialog.AddButton(LocalizationService.Instance["Common.Enable"], (_, _) =>
        {
            if (dontShowAgain.IsChecked == true)
            {
                Properties.Settings.Default.HighTorqueWarningDontShowAgain = true;
                Properties.Settings.Default.Save();
            }

            dialog.Hide();
            _isHighTorqueConfirmDialogVisible = false;
            onConfirmed();
        }, isPrimary: true);

        dialog.AddButton(LocalizationService.Instance["Common.Cancel"], (_, _) =>
        {
            dialog.Hide();
            _isHighTorqueConfirmDialogVisible = false;
            onCancelled();
        }, isPrimary: false);

        dialog.Show();
    }

    // ═══════════════════════════════════════════
    // 语言切换与界面自适应
    // ═══════════════════════════════════════════

    /// <summary>
    /// 构建设备显示名称，格式为"设备类型 型号"。
    /// 设备类型名称通过语言服务获取，支持中英文切换时自动刷新。
    /// </summary>
    private string BuildDeviceDisplayName()
    {
        _deviceTypeName = LocalizationService.Instance["Status.DeviceTypeBase"];
        return string.IsNullOrEmpty(_deviceModel) ? _deviceTypeName : $"{_deviceTypeName} {_deviceModel}";
    }

    /// <summary>
    /// 语言切换回调：当本地化服务通知语言变更时，
    /// 重新构建设备显示名称以反映当前语言环境。
    /// </summary>
    private void OnLanguageChanged(object? sender, PropertyChangedEventArgs e)
    {
        // PropertyChangedEventArgs 的 PropertyName 为 null 表示所有属性已变更（语言切换）
        if (e.PropertyName == null && DeviceModelName != null)
            DeviceModelName.Text = BuildDeviceDisplayName();
    }
}
