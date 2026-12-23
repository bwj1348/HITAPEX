using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json.Serialization;

namespace HITAPEX.Models.Usb;

/// <summary>基座参数完整快照，用于预设存取与修改比对（对应协议 0x2101）</summary>
/// <remarks>
/// 字段顺序与协议帧 offset 3-29 一致；睡眠灯光时间、待机灯效、风扇转速、
/// 扭矩模式等枚举字段均保存协议原始值。
/// </remarks>
public class BasePresetSnapshot
{
    /// <summary>最大转向角度（90-2520）</summary>
    [JsonPropertyName("maxSteeringAngle")]
    public ushort MaxSteeringAngle { get; set; }

    /// <summary>硬锁限位角（90-2520，不超过最大转向角）</summary>
    [JsonPropertyName("hardLockAngle")]
    public ushort HardLockAngle { get; set; }

    /// <summary>限位力度（0：柔和，1：均衡，2：强劲）</summary>
    [JsonPropertyName("limitStrength")]
    public byte LimitStrength { get; set; }

    /// <summary>机械阻尼</summary>
    [JsonPropertyName("mechDamping")]
    public byte MechDamping { get; set; }

    /// <summary>机械摩擦</summary>
    [JsonPropertyName("mechFriction")]
    public byte MechFriction { get; set; }

    /// <summary>机械惯量</summary>
    [JsonPropertyName("mechInertia")]
    public byte MechInertia { get; set; }

    /// <summary>机械回中</summary>
    [JsonPropertyName("mechCentering")]
    public byte MechCentering { get; set; }

    /// <summary>最大扭矩</summary>
    [JsonPropertyName("maxTorque")]
    public byte MaxTorque { get; set; }

    /// <summary>力反馈增益</summary>
    [JsonPropertyName("ffbGain")]
    public byte FfbGain { get; set; }

    /// <summary>路感细节增益</summary>
    [JsonPropertyName("roadDetailGain")]
    public byte RoadDetailGain { get; set; }

    /// <summary>力反馈平滑度（0-10）</summary>
    [JsonPropertyName("ffbSmoothing")]
    public byte FfbSmoothing { get; set; }

    /// <summary>扭矩变化率（0-10）</summary>
    [JsonPropertyName("torqueChangeRate")]
    public byte TorqueChangeRate { get; set; }

    /// <summary>回盘速度</summary>
    [JsonPropertyName("wheelReturnSpeed")]
    public byte WheelReturnSpeed { get; set; }

    /// <summary>游戏阻尼</summary>
    [JsonPropertyName("gameDamping")]
    public byte GameDamping { get; set; }

    /// <summary>游戏摩擦</summary>
    [JsonPropertyName("gameFriction")]
    public byte GameFriction { get; set; }

    /// <summary>游戏惯量</summary>
    [JsonPropertyName("gameInertia")]
    public byte GameInertia { get; set; }

    /// <summary>游戏回中</summary>
    [JsonPropertyName("gameCentering")]
    public byte GameCentering { get; set; }

    /// <summary>换挡震动（0-5）</summary>
    [JsonPropertyName("gearShiftVibration")]
    public byte GearShiftVibration { get; set; }

    /// <summary>力反馈反向（0：关闭，1：打开）</summary>
    [JsonPropertyName("forceReverse")]
    public byte ForceReverse { get; set; }

    /// <summary>睡眠灯光时间（0：从不，1：5分钟，2：10分钟，3：15分钟，4：30分钟，5：60分钟）</summary>
    [JsonPropertyName("sleepLightTime")]
    public byte SleepLightTime { get; set; }

    /// <summary>待机灯效（0：关灯，1：呼吸）</summary>
    [JsonPropertyName("standbyLightEffect")]
    public byte StandbyLightEffect { get; set; }

    /// <summary>灯效速度（0-5）</summary>
    [JsonPropertyName("lightEffectSpeed")]
    public byte LightEffectSpeed { get; set; }

    /// <summary>基座蓝牙开关（0：关闭，1：打开）</summary>
    [JsonPropertyName("baseBluetooth")]
    public byte BaseBluetooth { get; set; }

    /// <summary>风扇转速（0：轻柔，1：适中，2：强力，3：智能）</summary>
    [JsonPropertyName("fanSpeed")]
    public byte FanSpeed { get; set; }

    /// <summary>扭矩模式（0：安全模式，1：高扭矩模式）</summary>
    [JsonPropertyName("torqueMode")]
    public byte TorqueMode { get; set; }

    /// <summary>力反馈映射曲线控制点 X（固定 5 个点，0-100）</summary>
    [JsonPropertyName("ffbCurveXs")]
    public int[] FfbCurveXs { get; set; } = { 20, 40, 60, 80, 100 };

    /// <summary>力反馈映射曲线控制点 Y（固定 5 个点，0-100）</summary>
    [JsonPropertyName("ffbCurveYs")]
    public int[] FfbCurveYs { get; set; } = { 20, 40, 60, 80, 100 };

    /// <summary>逐字段比较基座参数是否一致，同时输出差异日志</summary>
    public bool ParametersEqual(BasePresetSnapshot other)
    {
        var diffs = new List<string>();

        void Check(string name, object? a, object? b)
        {
            if (!Equals(a, b))
                diffs.Add($"{name}: device={a}, preset={b}");
        }

        static string CurveKey(int[]? values) => values == null ? "" : string.Join(",", values);

        Check("MaxSteeringAngle", MaxSteeringAngle, other.MaxSteeringAngle);
        Check("HardLockAngle", HardLockAngle, other.HardLockAngle);
        Check("LimitStrength", LimitStrength, other.LimitStrength);
        Check("MechDamping", MechDamping, other.MechDamping);
        Check("MechFriction", MechFriction, other.MechFriction);
        Check("MechInertia", MechInertia, other.MechInertia);
        Check("MechCentering", MechCentering, other.MechCentering);
        Check("MaxTorque", MaxTorque, other.MaxTorque);
        Check("FfbGain", FfbGain, other.FfbGain);
        Check("RoadDetailGain", RoadDetailGain, other.RoadDetailGain);
        Check("FfbSmoothing", FfbSmoothing, other.FfbSmoothing);
        Check("TorqueChangeRate", TorqueChangeRate, other.TorqueChangeRate);
        Check("WheelReturnSpeed", WheelReturnSpeed, other.WheelReturnSpeed);
        Check("GameDamping", GameDamping, other.GameDamping);
        Check("GameFriction", GameFriction, other.GameFriction);
        Check("GameInertia", GameInertia, other.GameInertia);
        Check("GameCentering", GameCentering, other.GameCentering);
        Check("GearShiftVibration", GearShiftVibration, other.GearShiftVibration);
        Check("ForceReverse", ForceReverse, other.ForceReverse);
        Check("SleepLightTime", SleepLightTime, other.SleepLightTime);
        Check("StandbyLightEffect", StandbyLightEffect, other.StandbyLightEffect);
        Check("LightEffectSpeed", LightEffectSpeed, other.LightEffectSpeed);
        Check("BaseBluetooth", BaseBluetooth, other.BaseBluetooth);
        Check("FanSpeed", FanSpeed, other.FanSpeed);
        Check("TorqueMode", TorqueMode, other.TorqueMode);
        Check("FfbCurveXs", CurveKey(FfbCurveXs), CurveKey(other.FfbCurveXs));
        Check("FfbCurveYs", CurveKey(FfbCurveYs), CurveKey(other.FfbCurveYs));

        if (diffs.Count > 0)
        {
            Debug.WriteLine($"[BasePresetSnapshot.ParametersEqual] 发现 {diffs.Count} 处不一致:");
            foreach (var d in diffs)
                Debug.WriteLine($"  {d}");
            return false;
        }
        else
        {
            Debug.WriteLine("[BasePresetSnapshot.ParametersEqual] 参数完全一致");
            return true;
        }
    }

    /// <summary>校验参数值是否在合法范围内，返回错误消息列表（空列表表示通过）</summary>
    public List<string> Validate()
    {
        var errors = new List<string>();

        void InRange(string name, int value, int min, int max)
        {
            if (value < min || value > max)
                errors.Add($"{name}: {value}, 允许范围 [{min}, {max}]");
        }

        InRange("MaxSteeringAngle", MaxSteeringAngle, 90, 2520);
        InRange("HardLockAngle", HardLockAngle, 90, 2520);
        InRange("LimitStrength", LimitStrength, 0, 2);
        InRange("MechDamping", MechDamping, 0, 100);
        InRange("MechFriction", MechFriction, 0, 100);
        InRange("MechInertia", MechInertia, 0, 100);
        InRange("MechCentering", MechCentering, 0, 100);
        InRange("MaxTorque", MaxTorque, 0, 100);
        InRange("FfbGain", FfbGain, 0, 100);
        InRange("RoadDetailGain", RoadDetailGain, 0, 100);
        InRange("FfbSmoothing", FfbSmoothing, 0, 10);
        InRange("TorqueChangeRate", TorqueChangeRate, 0, 10);
        InRange("WheelReturnSpeed", WheelReturnSpeed, 0, 100);
        InRange("GameDamping", GameDamping, 0, 100);
        InRange("GameFriction", GameFriction, 0, 100);
        InRange("GameInertia", GameInertia, 0, 100);
        InRange("GameCentering", GameCentering, 0, 100);
        InRange("GearShiftVibration", GearShiftVibration, 0, 5);
        InRange("ForceReverse", ForceReverse, 0, 1);
        InRange("SleepLightTime", SleepLightTime, 0, 5);
        InRange("StandbyLightEffect", StandbyLightEffect, 0, 1);
        InRange("LightEffectSpeed", LightEffectSpeed, 0, 5);
        InRange("BaseBluetooth", BaseBluetooth, 0, 1);
        InRange("FanSpeed", FanSpeed, 0, 3);
        InRange("TorqueMode", TorqueMode, 0, 1);

        void ValidateCurve(string name, int[]? values)
        {
            if (values is not { Length: 5 })
            {
                errors.Add($"{name}: 必须包含 5 个控制点");
                return;
            }

            for (var i = 0; i < values.Length; i++)
                InRange($"{name}[{i}]", values[i], 0, 100);
        }

        ValidateCurve("FfbCurveXs", FfbCurveXs);
        ValidateCurve("FfbCurveYs", FfbCurveYs);

        return errors;
    }
}
