namespace HITAPEX.Models.Usb;

/// <summary>设备上报的基座属性参数（协议 0x2101 Get 响应）</summary>
/// <remarks>
/// 字段顺序与协议帧 offset 3-29 一一对应：
/// 转向角、限位、机械手感、力反馈、游戏力、遥测效果、灯效、蓝牙、风扇和工作模式。
/// </remarks>
public class BaseParametersResponse
{
    /// <summary>最大转向角度（90-2520）</summary>
    public ushort MaxSteeringAngle { get; set; }

    /// <summary>硬锁限位角（90-2520，不超过最大转向角）</summary>
    public ushort HardLockAngle { get; set; }

    /// <summary>限位力度（0：柔和，1：均衡，2：强劲）</summary>
    public byte LimitStrength { get; set; }

    /// <summary>机械阻尼</summary>
    public byte MechDamping { get; set; }

    /// <summary>机械摩擦</summary>
    public byte MechFriction { get; set; }

    /// <summary>机械惯量</summary>
    public byte MechInertia { get; set; }

    /// <summary>机械回中</summary>
    public byte MechCentering { get; set; }

    /// <summary>最大扭矩</summary>
    public byte MaxTorque { get; set; }

    /// <summary>力反馈增益</summary>
    public byte FfbGain { get; set; }

    /// <summary>路感细节增益</summary>
    public byte RoadDetailGain { get; set; }

    /// <summary>力反馈平滑度（0-10）</summary>
    public byte FfbSmoothing { get; set; }

    /// <summary>扭矩变化率（0-10）</summary>
    public byte TorqueChangeRate { get; set; }

    /// <summary>回盘速度</summary>
    public byte WheelReturnSpeed { get; set; }

    /// <summary>游戏阻尼</summary>
    public byte GameDamping { get; set; }

    /// <summary>游戏摩擦</summary>
    public byte GameFriction { get; set; }

    /// <summary>游戏惯量</summary>
    public byte GameInertia { get; set; }

    /// <summary>游戏回中</summary>
    public byte GameCentering { get; set; }

    /// <summary>换挡震动（0-5）</summary>
    public byte GearShiftVibration { get; set; }

    /// <summary>力反馈反向（0：关闭，1：打开）</summary>
    public byte ForceReverse { get; set; }

    /// <summary>睡眠灯光时间（0：从不，1：5分钟，2：10分钟，3：15分钟，4：30分钟，5：60分钟）</summary>
    public byte SleepLightTime { get; set; }

    /// <summary>待机灯效（0：关灯，1：呼吸）</summary>
    public byte StandbyLightEffect { get; set; }

    /// <summary>灯效速度（0-5）</summary>
    public byte LightEffectSpeed { get; set; }

    /// <summary>基座蓝牙开关（0：关闭，1：打开）</summary>
    public byte BaseBluetooth { get; set; }

    /// <summary>风扇转速（0：轻柔，1：适中，2：强力，3：智能）</summary>
    public byte FanSpeed { get; set; }

    /// <summary>扭矩模式（0：安全模式，1：高扭矩模式）</summary>
    public byte TorqueMode { get; set; }
}
