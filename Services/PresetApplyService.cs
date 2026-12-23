using System.Diagnostics;
using HITAPEX.Models;
using HITAPEX.Models.Usb;
using HITAPEX.Services.Usb;
using HITAPEX.Views.DeviceParameters;

namespace HITAPEX.Services;

/// <summary>单类设备预设下发状态</summary>
public enum PresetApplyStatus
{
    /// <summary>已下发</summary>
    Applied,
    /// <summary>该类设备未选择预设</summary>
    SkippedNoSelection,
    /// <summary>预设已删除/改名</summary>
    SkippedPresetNotFound,
    /// <summary>未找到已连接设备</summary>
    SkippedNoDevice,
    /// <summary>排挡等未实现类型</summary>
    SkippedUnsupported,
    /// <summary>发送异常</summary>
    Failed
}

/// <summary>一次预设下发的结果</summary>
public sealed class PresetApplyResult
{
    public Dictionary<DeviceType, PresetApplyStatus> DeviceStatuses { get; } = new();

    public IReadOnlySet<DeviceType> PendingDeviceTypes =>
        DeviceStatuses.Where(kv => kv.Value == PresetApplyStatus.SkippedNoDevice)
                      .Select(kv => kv.Key)
                      .ToHashSet();

    public bool HasPendingDevice => PendingDeviceTypes.Count > 0;
}

/// <summary>
/// 预设下发服务 —— 按游戏读取保存的四类预设选择，解析 PresetItem 并下发到对应设备。
/// 应用内启动与应用外进程监听共用。
/// </summary>
public static class PresetApplyService
{
    private static readonly DeviceType[] DeviceTypes =
    [
        DeviceType.Base,
        DeviceType.Wheel,
        DeviceType.Pedal,
        DeviceType.Shifter
    ];

    /// <summary>按游戏读取已保存的四类预设选择并下发。</summary>
    public static PresetApplyResult ApplyForGame(int gameId)
        => ApplyForGame(gameId, null);

    /// <summary>重试时跳过已成功的设备类型。</summary>
    public static PresetApplyResult ApplyForGame(int gameId, IReadOnlySet<DeviceType>? skipDeviceTypes)
    {
        var result = new PresetApplyResult();
        var selections = App.GameDataService?.GetPresetSelections(gameId)
                         ?? new Dictionary<DeviceType, PresetSelectionEntry>();

        foreach (var deviceType in DeviceTypes)
        {
            if (skipDeviceTypes != null && skipDeviceTypes.Contains(deviceType))
                continue;

            if (!selections.TryGetValue(deviceType, out var selection) ||
                string.IsNullOrWhiteSpace(selection.Name))
            {
                result.DeviceStatuses[deviceType] = PresetApplyStatus.SkippedNoSelection;
                continue;
            }

            if (deviceType == DeviceType.Shifter)
            {
                result.DeviceStatuses[deviceType] = PresetApplyStatus.SkippedUnsupported;
                Debug.WriteLine($"[PresetApply] 排挡预设暂不支持: game={gameId}, preset={selection.Name}");
                continue;
            }

            var preset = ResolvePreset(deviceType, selection);
            if (preset == null)
            {
                result.DeviceStatuses[deviceType] = PresetApplyStatus.SkippedPresetNotFound;
                Debug.WriteLine($"[PresetApply] 未找到预设: game={gameId}, type={deviceType}, name={selection.Name}, personal={selection.IsPersonal}");
                continue;
            }

            var targetDevice = FindTargetDevice(deviceType);
            if (targetDevice == null)
            {
                result.DeviceStatuses[deviceType] = PresetApplyStatus.SkippedNoDevice;
                Debug.WriteLine($"[PresetApply] 未找到已连接的{deviceType}设备，跳过预设: game={gameId}, preset={preset.Name}");
                continue;
            }

            try
            {
                switch (deviceType)
                {
                    case DeviceType.Pedal when preset.PedalParameters != null:
                        ApplyPedalPreset(targetDevice, preset);
                        break;
                    case DeviceType.Wheel when preset.WheelParameters != null:
                        ApplyWheelPreset(targetDevice, preset);
                        break;
                    case DeviceType.Base when preset.BaseParameters != null:
                        ApplyBasePreset(targetDevice, preset);
                        break;
                    default:
                        result.DeviceStatuses[deviceType] = PresetApplyStatus.Failed;
                        Debug.WriteLine($"[PresetApply] {deviceType} 预设参数为空: game={gameId}, preset={preset.Name}");
                        continue;
                }

                if (App.ProtocolService != null)
                    App.ProtocolService.SetPresetName(targetDevice.DeviceKey, deviceType, preset.Name);

                result.DeviceStatuses[deviceType] = PresetApplyStatus.Applied;
                Debug.WriteLine($"[PresetApply] 预设已应用: game={gameId}, type={deviceType}, device={targetDevice.DeviceKey}, preset={preset.Name}");
            }
            catch (Exception ex)
            {
                result.DeviceStatuses[deviceType] = PresetApplyStatus.Failed;
                Debug.WriteLine($"[PresetApply] 应用预设失败: game={gameId}, type={deviceType}, preset={preset.Name}, error={ex.Message}");
            }
        }

        return result;
    }

    /// <summary>按设备类型与名称+来源解析预设。</summary>
    private static PresetItem? ResolvePreset(DeviceType deviceType, PresetSelectionEntry selection)
    {
        if (App.PresetService == null)
            return null;

        var presets = selection.IsPersonal
            ? App.PresetService.LoadPersonalPresets(deviceType)
            : App.PresetService.LoadOfficialPresets(deviceType);

        return presets.FirstOrDefault(p =>
            p.Name == selection.Name && p.IsPersonal == selection.IsPersonal);
    }

    /// <summary>查找对应设备类型的第一台已连接正常模式设备。</summary>
    public static UsbDeviceInfo? FindTargetDevice(DeviceType deviceType)
    {
        var connectedDevices = App.UsbManager?.ConnectedDevices;
        if (connectedDevices == null)
            return null;

        return connectedDevices.FirstOrDefault(d =>
        {
            var descriptor = DeviceRegistry.FindByVidPid(d.Vid, d.Pid);
            return descriptor != null
                   && descriptor.DeviceType == deviceType
                   && descriptor.IsNormalMode(d.Vid, d.Pid);
        });
    }

    /// <summary>将踏板预设参数下发到设备</summary>
    private static void ApplyPedalPreset(UsbDeviceInfo device, PresetItem preset)
    {
        if (App.UsbManager == null || preset.PedalParameters == null) return;

        var p = preset.PedalParameters;
        var clutchPoints = new byte[]
        {
            p.ClutchPoint1Y, p.ClutchPoint1X,
            p.ClutchPoint2Y, p.ClutchPoint2X,
            p.ClutchPoint3Y, p.ClutchPoint3X,
            p.ClutchPoint4Y, p.ClutchPoint4X,
        };
        var brakePoints = new byte[]
        {
            p.BrakePoint1Y, p.BrakePoint1X,
            p.BrakePoint2Y, p.BrakePoint2X,
            p.BrakePoint3Y, p.BrakePoint3X,
            p.BrakePoint4Y, p.BrakePoint4X,
        };
        var throttlePoints = new byte[]
        {
            p.ThrottlePoint1Y, p.ThrottlePoint1X,
            p.ThrottlePoint2Y, p.ThrottlePoint2X,
            p.ThrottlePoint3Y, p.ThrottlePoint3X,
            p.ThrottlePoint4Y, p.ThrottlePoint4X,
        };

        var cmd = DeviceProtocolService.BuildSetPedalParametersCommand(
            p.ClutchDirection, clutchPoints, p.ClutchDeadZoneFront, p.ClutchDeadZoneRear,
            p.BrakeDirection, brakePoints, p.BrakeDeadZoneFront, p.BrakeDeadZoneRear,
            p.ThrottleDirection, throttlePoints, p.ThrottleDeadZoneFront, p.ThrottleDeadZoneRear);

        App.UsbManager.SendToDevice(device.DeviceKey, cmd);
    }

    /// <summary>将面盘预设参数下发到设备（6 条协议命令）</summary>
    private static void ApplyWheelPreset(UsbDeviceInfo device, PresetItem preset)
    {
        if (App.UsbManager == null || preset.WheelParameters == null) return;

        var s = preset.WheelParameters;

        // 0x2103 转速灯基础模式
        var rpmLedColors = new byte[12][];
        for (int i = 0; i < 12; i++)
        {
            var idx = Math.Clamp(s.RpmColors[i], 0, 8);
            rpmLedColors[i] = (byte[])DeviceProtocolService.ColorIndexToRgb[idx].Clone();
        }
        var cmd1 = DeviceProtocolService.BuildSetWheelRpmBaseModeCommand(
            (byte)s.RpmBaseLightMode, (byte)s.RpmBaseLightSpeed, rpmLedColors);
        App.UsbManager.SendToDevice(device.DeviceKey, cmd1);

        // 0x2104 转速灯转速指示
        var triggerValues = new ushort[12];
        var triggerLedColors = new byte[12][];
        for (int i = 0; i < 12; i++)
        {
            triggerValues[i] = (ushort)s.RpmValues[i];
            var ci = Math.Clamp(s.RpmColors[i], 0, 8);
            triggerLedColors[i] = (byte[])DeviceProtocolService.ColorIndexToRgb[ci].Clone();
        }
        var cmd2 = DeviceProtocolService.BuildSetWheelRpmIndicatorCommand(
            (byte)s.RpmDisplayMode, triggerValues, triggerLedColors);
        App.UsbManager.SendToDevice(device.DeviceKey, cmd2);

        // 0x2105 转速灯模式属性
        var strobeColorIdx = Math.Clamp(s.RpmStrobeColor, 0, 8);
        var strobeColor = DeviceProtocolService.ColorIndexToRgb[strobeColorIdx];
        var cmd3 = DeviceProtocolService.BuildSetWheelRpmModeCommand(
            (byte)s.RpmBrightness, (byte)(s.RpmTelemetryEnabled ? 0 : 1), (byte)s.RpmLightMode,
            (byte)s.RpmStrobeMode, (byte)s.RpmSpeed,
            strobeColor[0], strobeColor[1], strobeColor[2], (byte)s.RpmCapValue);
        App.UsbManager.SendToDevice(device.DeviceKey, cmd3);

        // 0x2106 按键灯全局属性
        var unifiedColorIdx = Math.Clamp(s.GlobalKeyColor, 0, 8);
        var unifiedColor = DeviceProtocolService.ColorIndexToRgb[unifiedColorIdx];
        var cmd4 = DeviceProtocolService.BuildSetWheelButtonLightGlobalCommand(
            (byte)(s.KeyColorEnabled ? 1 : 0), (byte)s.KeyBrightness,
            unifiedColor[0], unifiedColor[1], unifiedColor[2]);
        App.UsbManager.SendToDevice(device.DeviceKey, cmd4);

        // 0x2107 按键灯单独效果（14 个可调按键）
        for (int adjIdx = 0; adjIdx < 14; adjIdx++)
        {
            var btnColorIdx = Math.Clamp(s.ButtonColors[adjIdx], 0, 8);
            var btnColor = DeviceProtocolService.ColorIndexToRgb[btnColorIdx];
            var telemetryFunc = s.ButtonTelemetryEnabled[adjIdx]
                ? (byte)(s.ButtonTelemetryFunc[adjIdx] + 1) : (byte)0;
            var flashSpeed = s.ButtonTelemetryLightEffect[adjIdx] == 0
                ? (byte)0xFF : (byte)s.ButtonSpeeds[adjIdx];
            var tcIdx = Math.Clamp(s.ButtonTelemetryTriggerColor[adjIdx], 0, 8);
            var tcColor = DeviceProtocolService.ColorIndexToRgb[tcIdx];

            var cmd5 = DeviceProtocolService.BuildSetWheelButtonLightCommand(
                (byte)adjIdx, btnColor[0], btnColor[1], btnColor[2],
                telemetryFunc, flashSpeed, tcColor[0], tcColor[1], tcColor[2]);
            App.UsbManager.SendToDevice(device.DeviceKey, cmd5);
        }

        // 0x2108 睡眠和拨片
        var sleepTime = s.SleepLightDuration switch
        {
            0 => (byte)1, 1 => (byte)2, 2 => (byte)3, 3 => (byte)4, 4 => (byte)5, 5 => (byte)0, _ => (byte)5
        };
        var sleepEffect = s.StandbyLightEffect == 0 ? (byte)1 : (byte)0;
        var clutchPaddleMode = s.ClutchMode switch
        {
            0 => (byte)1, 1 => (byte)0, 2 => (byte)2, _ => (byte)0
        };
        var cmd6 = DeviceProtocolService.BuildSetWheelSleepAndPaddleCommand(
            sleepTime, sleepEffect, (byte)s.GlobalFlashSpeed,
            clutchPaddleMode, (byte)Math.Round(s.ClutchPointValue));
        App.UsbManager.SendToDevice(device.DeviceKey, cmd6);
    }

    /// <summary>将基座预设参数下发到设备（0x2101 协议）</summary>
    private static void ApplyBasePreset(UsbDeviceInfo device, PresetItem preset)
    {
        if (App.UsbManager == null || preset.BaseParameters == null) return;

        var p = preset.BaseParameters;
        var cmd = DeviceProtocolService.BuildSetBaseParametersCommand(
            p.MaxSteeringAngle, p.HardLockAngle, p.LimitStrength,
            p.MechDamping, p.MechFriction, p.MechInertia, p.MechCentering,
            p.MaxTorque, p.FfbGain, p.RoadDetailGain,
            p.FfbSmoothing, p.TorqueChangeRate, p.WheelReturnSpeed,
            p.GameDamping, p.GameFriction, p.GameInertia, p.GameCentering,
            p.GearShiftVibration, p.ForceReverse,
            p.SleepLightTime, p.StandbyLightEffect, p.LightEffectSpeed,
            p.BaseBluetooth, p.FanSpeed, p.TorqueMode);

        App.UsbManager.SendToDevice(device.DeviceKey, cmd);

        // 0x2111 力反馈映射曲线（5 个控制点）
        var curveXs = new byte[5];
        var curveYs = new byte[5];
        for (int i = 0; i < 5; i++)
        {
            curveXs[i] = (byte)Math.Clamp(p.FfbCurveXs?[i] ?? 0, 0, 100);
            curveYs[i] = (byte)Math.Clamp(p.FfbCurveYs?[i] ?? 0, 0, 100);
        }
        var curveCmd = DeviceProtocolService.BuildSetBaseFfbCurveCommand(curveXs, curveYs);
        App.UsbManager.SendToDevice(device.DeviceKey, curveCmd);
    }
}
