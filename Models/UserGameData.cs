namespace HITAPEX.Models;

/// <summary>
/// 用户对单个游戏的操作数据（需持久化到本地）。
/// 只有用户操作产生的字段才需要缓存，游戏元数据来自硬编码配置。
/// </summary>
public class UserGameData
{
    public bool IsPinned { get; set; }
    public string LaunchPath { get; set; } = "";
    public DateTime? LastLaunchTime { get; set; }
    public LaunchModeUdf LaunchMode { get; set; } = LaunchModeUdf.Steam;

    /// <summary>是否在启动本游戏时自动应用预设</summary>
    public bool AutoApplyPreset { get; set; }

    /// <summary>
    /// 按设备类型保存的预设选择，key 为 DeviceType.ToString()（Base/Wheel/Pedal/Shifter）。
    /// 未出现的 key 表示该设备类型未选择预设。
    /// </summary>
    public Dictionary<string, PresetSelectionEntry> PresetSelections { get; set; } = new();
}

/// <summary>单个设备类型的预设选择（用于按游戏持久化）</summary>
public sealed class PresetSelectionEntry
{
    /// <summary>预设名称</summary>
    public string Name { get; set; } = "";

    /// <summary>是否为个人预设</summary>
    public bool IsPersonal { get; set; }
}

/// <summary>用户数据中的启动模式（用于 JSON 序列化）</summary>
public enum LaunchModeUdf
{
    /// <summary>通过 Steam 启动</summary>
    Steam,
    /// <summary>通过自定义路径启动</summary>
    CustomPath
}
