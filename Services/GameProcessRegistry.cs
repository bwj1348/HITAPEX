using System.Diagnostics;
using System.IO;

namespace HITAPEX.Services;

/// <summary>单个游戏的进程名信息</summary>
public sealed record GameProcessInfo(string[] ProcessNames);

/// <summary>
/// 游戏进程名注册表 —— 只保存实际游戏/模拟器进程名。
/// 启动器、反作弊、UI 进程不进入映射，避免误触发或阻止遥测停止。
/// </summary>
public static class GameProcessRegistry
{
    private static readonly Dictionary<int, string[]> ProcessNames = new()
    {
        // Assetto Corsa 系列
        { 244210,  ["AssettoCorsa"] },
        { 805550,  ["acc", "AC2-Win64-Shipping"] },
        { 3917090, ["acr"] },
        { 3058630, ["AssettoCorsaEVO"] },
        // F1 系列
        { 1692250, ["F1_22"] },
        { 2108330, ["F1_23"] },
        { 2488620, ["F1_24"] },
        { 3059520, ["F1_25"] },
        // Forza 系列
        { 2440510, ["forza_steamworks_release_final"] },
        { 1293830, ["ForzaHorizon4"] },
        { 1551360, ["ForzaHorizon5"] },
        { 2483190, ["forzahorizon6"] },
        // DiRT 系列
        { 421020,  ["dirt4"] },
        { 690790,  ["dirtrally2"] },
        // rFactor / LMU 系列
        { 365960,  ["rFactor2"] },
        { 2399420, ["Le Mans Ultimate"] },
        // Project CARS / AMS2 系列
        { 378860,  ["pCARS2", "pCARS2AVX"] },
        { 958400,  ["pCARS3", "pCARS3AVX"] },
        { 1066890, ["AMS2", "AMS2AVX"] },
        // WRC 系列
        { 1004750, ["WRC8"] },
        { 1267540, ["WRC9"] },
        { 1462810, ["WRC10"] },
        { 1953520, ["WRCG", "WRCGenerations"] },
        // EA WRC：只保留实际游戏进程，EAAntiCheat.* 不进入映射
        { 1849250, ["WRC"] },
        // iRacing：iRacingUI 不进入映射，只保留模拟器进程（DX11/DX12 名称一并覆盖）
        { 266410,  ["iRacingSim64DX11", "iRacingSim64DX12", "iRacing", "iRacing.com Simulator"] },
        { 211500,  ["RRRE", "RRRE64"] },
        { 284160,  ["BeamNG.drive", "BeamNG.drive.x64"] },
        { 299970,  ["ProjectMotorRacing", "ProjectMotorRacingGame"] },
        { 2077750, ["Rennsport", "Rennsport-Win64-Shipping"] },
        { 1203190, ["Wreckfest2"] },
        // 模拟驾驶
        { 227300,  ["eurotrucks2"] },
        { 270880,  ["amtrucks"] },
        // 非 Steam 游戏：启动器不进入映射
        { 22, ["RichardBurnsRally_SSE"] },
        { 25, ["LFS"] },
    };

    /// <summary>获取注册信息。</summary>
    public static bool TryGet(int gameId, out GameProcessInfo info)
    {
        if (ProcessNames.TryGetValue(gameId, out var names))
        {
            info = new GameProcessInfo(names);
            return true;
        }

        info = new GameProcessInfo([]);
        return false;
    }

    /// <summary>
    /// 获取有效进程名：注册名 + 自定义启动路径的文件名兜底，去重后返回。
    /// </summary>
    public static string[] GetProcessNames(int gameId, string? launchPath = null)
    {
        var result = new List<string>();
        if (ProcessNames.TryGetValue(gameId, out var names))
            result.AddRange(names);

        if (!string.IsNullOrWhiteSpace(launchPath))
        {
            try
            {
                var fallback = Path.GetFileNameWithoutExtension(launchPath);
                var selfName = Process.GetCurrentProcess().ProcessName;

                // 防止把 HITAPEX 自身配置成游戏路径时被误判为“游戏正在运行”
                if (!string.IsNullOrWhiteSpace(fallback) &&
                    !string.Equals(fallback, selfName, StringComparison.OrdinalIgnoreCase))
                {
                    result.Add(fallback);
                }
            }
            catch
            {
                // 路径非法时忽略兜底名
            }
        }

        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>已注册的 GameId 集合。</summary>
    public static IReadOnlyCollection<int> SupportedGameIds => ProcessNames.Keys;
}
