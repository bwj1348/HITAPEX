namespace HITAPEX.Services;

/// <summary>将新版支持表归并为原页面的 28 项。组合项只要有一项可用即显示支持。</summary>
internal sealed record TelemetryParameter(string LocKey, params string[] CsvNames)
{
    public bool IsSupported(IReadOnlyDictionary<string, bool>? table) =>
        table != null && CsvNames.Any(name => table.GetValueOrDefault(name));

    public static readonly IReadOnlyList<TelemetryParameter> All =
    [
        new("Telemetry.Rpm", "当前转速"),
        new("Telemetry.Speed", "车速(km/h)"),
        new("Telemetry.Gear", "档位"),
        new("Telemetry.PitLimiter", "维修区限速是否开启"),
        new("Telemetry.BrakeTravel", "刹车行程"),
        new("Telemetry.ThrottleTravel", "油门行程"),
        new("Telemetry.ClutchTravel", "离合行程"),
        new("Telemetry.DriverRanking", "排名"),
        new("Telemetry.CurrentLapTime", "当前圈时"),
        new("Telemetry.PreviousLapTime", "上一圈圈时"),
        new("Telemetry.FastestLapTime", "最佳圈时"),
        new("Telemetry.Drs", "DRS是否可用", "DRS是否触发"),
        new("Telemetry.Tc", "TC是否触发", "TC档位"),
        new("Telemetry.Abs", "ABS是否触发", "ABS档位"),
        new("Telemetry.TcCut", "牵引力控制削减档位"),
        new("Telemetry.WheelLocked", "车轮抱死"),
        new("Telemetry.WheelSlipping", "车轮打滑"),
        new("Telemetry.Flags", "绿旗", "蓝旗", "黄旗", "黑旗", "白旗", "方格旗",
            "处罚旗", "橙旗", "红旗", "安全车", "虚拟安全车"),
        new("Telemetry.TireTemperature", "轮胎核心温度", "胎面内侧温度", "胎面中间温度", "胎面外侧温度"),
        new("Telemetry.TirePressure", "轮胎压力"),
        new("Telemetry.TireWear", "轮胎磨损"),
        new("Telemetry.BrakeTemperature", "刹车温度"),
        new("Telemetry.TurboPressure", "涡轮增压压力"),
        new("Telemetry.Ers", "ERS电量百分比", "ERS部署模式", "ERS回收级别", "本圈ERS释放", "本圈ERS回收"),
        new("Telemetry.FuelLevel", "剩余油量(升)", "剩余油量百分比"),
        new("Telemetry.WaterTemperature", "水温"),
        new("Telemetry.OilTemperature", "油温"),
        new("Telemetry.EngineMap", "发动机动力档位(Map)")
    ];
}
