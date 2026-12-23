using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using HITAPEX.Models;

namespace HITAPEX.Services;

/// <summary>
/// 遥测配置服务：根据游戏 ID 执行对应的遥测配置文件部署操作。
/// </summary>
public static class TelemetryConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    /// <summary>
    /// 为指定游戏应用遥测配置。成功返回 true。
    /// </summary>
    public static bool ApplyConfig(GameItem game)
    {
        var port = TelemetryUdpSettingsService.GetEffectiveListenPort(game.Id);
        return game.Id switch
        {
            25      => ApplyLfsConfig(game, port),                             // Live for Speed
            365960  => ApplyRFactor2Config(game),                              // rFactor 2
            2399420 => ApplyLmuConfig(game),                                   // Le Mans Ultimate
            421020  => ApplyMotionConfig("DiRT 4", port, "DiRT4"),             // DiRT 4
            690790  => ApplyMotionConfig("DiRT Rally 2.0", port, "DiRTRally2"),// DiRT Rally 2.0
            227300  => ApplyScsConfig(game),                                   // Euro Truck Simulator 2
            270880  => ApplyScsConfig(game),                                   // American Truck Simulator
            1692250 => ApplyMotionConfig("F1 22", port),                       // F1 22
            2108330 => ApplyMotionConfig("F1 23", port),                       // F1 23
            2488620 => ApplyMotionConfig("F1 24", port),                       // F1 24
            3059520 => ApplyMotionConfig("F1 25", port),                       // F1 25 / 26
            1953520 => ApplyWrcgConfig(port),                                  // WRC Generations
            1849250 => ApplyEaWrcConfig(port),                                 // EA Sports WRC
            1004750 => ApplyWrcConfig(game),                                   // WRC 8
            1267540 => ApplyWrcConfig(game),                                   // WRC 9
            1462810 => ApplyWrcConfig(game),                                   // WRC 10
            _ => false
        };
    }

    /// <summary>
    /// 通用的源文件复制逻辑。
    /// </summary>
    private static bool CopyConfigFile(string srcRelativePath, string destPath)
    {
        var srcPath = Path.Combine(AppContext.BaseDirectory, "Assets", "TelemetryConfigs", srcRelativePath);
        if (!File.Exists(srcPath))
        {
            Debug.WriteLine($"[TelemetryConfig] 源配置文件不存在: {srcPath}");
            return false;
        }

        try
        {
            var destDir = Path.GetDirectoryName(destPath);
            if (destDir != null)
                Directory.CreateDirectory(destDir);

            File.Copy(srcPath, destPath, overwrite: true);
            Debug.WriteLine($"[TelemetryConfig] 配置文件已部署到: {destPath}");
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TelemetryConfig] 配置文件部署失败: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// 根据当前启动方式获取游戏根目录。
    /// CustomPath 模式 → LaunchPath 所在目录；Steam 模式 → Steam 安装目录。
    /// </summary>
    private static string? ResolveGameRoot(GameItem game)
    {
        if (game.LaunchMode == LaunchModeUdf.CustomPath)
        {
            // 自定义路径启动 → 取其所在目录
            if (!string.IsNullOrWhiteSpace(game.LaunchPath) && File.Exists(game.LaunchPath))
                return Path.GetDirectoryName(game.LaunchPath);

            return null;
        }

        // Steam 启动 → Steam 安装目录
        if (!string.IsNullOrWhiteSpace(game.SteamId) && game.SteamId != "22" && game.SteamId != "25")
        {
            var steamInstall = new SteamInstallService();
            var info = steamInstall.CheckInstalled([game.SteamId]);
            if (info.TryGetValue(game.SteamId, out var si) && si.IsInstalled && si.InstallDir != null)
                return si.InstallDir;
        }

        return null;
    }

    // ════════════════════════════════════════════════════════════════
    //  LFS
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// LFS — 只更新 OutGauge 设置，缺失时使用内置模板。
    /// </summary>
    private static bool ApplyLfsConfig(GameItem game, ushort port)
    {
        var gameRoot = ResolveGameRoot(game);
        if (gameRoot == null)
        {
            Debug.WriteLine("[TelemetryConfig] LFS 游戏根目录未找到，请先设置自定义启动路径或通过 Steam 安装");
            return false;
        }

        try
        {
            var path = Path.Combine(gameRoot, "cfg.txt");
            if (!File.Exists(path) && !CopyConfigFile("LFS/cfg.txt", path)) return false;
            ConfigureOutGauge(path, port);
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TelemetryConfig] LFS 配置失败: {ex.Message}");
            return false;
        }
    }

    internal static void ConfigureOutGauge(string path, ushort port)
    {
        // 仅修改 ASCII 的 OutGauge 行，其他行按原字节保留。
        var lines = File.ReadAllLines(path, System.Text.Encoding.Latin1).ToList();
        foreach (var setting in new[] { "Mode 1", "Delay 1", "IP 127.0.0.1", $"Port {port}" })
        {
            var key = "OutGauge " + setting.Split(' ')[0] + " ";
            int index = lines.FindIndex(line => line.StartsWith(key, StringComparison.OrdinalIgnoreCase));
            if (index < 0) lines.Add("OutGauge " + setting);
            else lines[index] = "OutGauge " + setting;
        }
        File.WriteAllLines(path, lines, System.Text.Encoding.Latin1);
    }

    // ════════════════════════════════════════════════════════════════
    //  rFactor 2 / LMU
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// rFactor 2 — 将 rFactor2SharedMemoryMapPlugin64.dll 复制到 Plugins\。
    /// Steam 模式 → [rF2]\Bin64\Plugins\；CustomPath 模式 → exe 同级 Plugins\。
    /// </summary>
    private static bool ApplyRFactor2Config(GameItem game)
    {
        if (game.LaunchMode == LaunchModeUdf.CustomPath)
        {
            if (string.IsNullOrWhiteSpace(game.LaunchPath) || !File.Exists(game.LaunchPath))
            {
                Debug.WriteLine("[TelemetryConfig] rF2 自定义路径无效，请先设置启动路径");
                return false;
            }

            var exeDir = Path.GetDirectoryName(game.LaunchPath)!;
            return CopyConfigFile("rF2lmu/rFactor2SharedMemoryMapPlugin64.dll",
                Path.Combine(exeDir, "Plugins", "rFactor2SharedMemoryMapPlugin64.dll"));
        }

        var gameRoot = ResolveGameRoot(game);
        if (gameRoot == null)
        {
            Debug.WriteLine("[TelemetryConfig] rFactor 2 Steam 游戏根目录未找到");
            return false;
        }

        return CopyConfigFile("rF2lmu/rFactor2SharedMemoryMapPlugin64.dll",
            Path.Combine(gameRoot, "Bin64", "Plugins", "rFactor2SharedMemoryMapPlugin64.dll"));
    }

    /// <summary>
    /// LMU — 将 rFactor2SharedMemoryMapPlugin64.dll 复制到 Plugins\，并更新 CustomPluginVariables.JSON。
    /// Steam 模式 → [LMU]\Plugins\；CustomPath 模式 → exe 同级 Plugins\。
    /// </summary>
    private static bool ApplyLmuConfig(GameItem game)
    {
        string dllDestPath;

        if (game.LaunchMode == LaunchModeUdf.CustomPath)
        {
            if (string.IsNullOrWhiteSpace(game.LaunchPath) || !File.Exists(game.LaunchPath))
            {
                Debug.WriteLine("[TelemetryConfig] LMU 自定义路径无效，请先设置启动路径");
                return false;
            }

            var exeDir = Path.GetDirectoryName(game.LaunchPath)!;
            dllDestPath = Path.Combine(exeDir, "Plugins", "rFactor2SharedMemoryMapPlugin64.dll");

            if (!CopyConfigFile("rF2lmu/rFactor2SharedMemoryMapPlugin64.dll", dllDestPath))
                return false;

            return ApplyLmuPluginJson(exeDir);
        }

        var gameRoot = ResolveGameRoot(game);
        if (gameRoot == null)
        {
            Debug.WriteLine("[TelemetryConfig] LMU Steam 游戏根目录未找到");
            return false;
        }

        dllDestPath = Path.Combine(gameRoot, "Plugins", "rFactor2SharedMemoryMapPlugin64.dll");
        if (!CopyConfigFile("rF2lmu/rFactor2SharedMemoryMapPlugin64.dll", dllDestPath))
            return false;

        return ApplyLmuPluginJson(gameRoot);
    }

    /// <summary>
    /// LMU — 在 UserData\player\CustomPluginVariables.JSON 中确保插件已启用。
    /// </summary>
    private static bool ApplyLmuPluginJson(string gameRoot)
    {
        var jsonPath = Path.Combine(gameRoot, "UserData", "player", "CustomPluginVariables.JSON");
        const string pluginKey = "rFactor2SharedMemoryMapPlugin64.dll";

        try
        {
            var dir = Path.GetDirectoryName(jsonPath);
            if (dir != null)
                Directory.CreateDirectory(dir);

            // 读取已有 JSON，不存在则创建空对象
            var jsonObj = File.Exists(jsonPath)
                ? JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(jsonPath)) ?? []
                : [];

            // 插件配置模板
            var defaultConfig = new Dictionary<string, object>
            {
                [" Enabled"] = 1,
                ["DebugISIInternals"] = 0,
                ["DebugOutputLevel"] = 0,
                ["DebugOutputSource"] = 1,
                ["DedicatedServerMapGlobally"] = 0,
                ["EnableDirectMemoryAccess"] = 0,
                ["EnableHWControlInput"] = 1,
                ["EnableRulesControlInput"] = 0,
                ["EnableWeatherControlInput"] = 0,
                ["UnsubscribedBuffersMask"] = 160
            };

            // 合并：已有条目则保留已有值但确保 Enabled 为 1，没有则写入默认
            if (jsonObj.TryGetValue(pluginKey, out var existing) &&
                existing.ValueKind == JsonValueKind.Object)
            {
                // 检查 " Enabled" 是否为 1，不是则设为 1
                var existingCfg = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(existing.GetRawText());
                if (existingCfg != null)
                {
                    if (existingCfg.TryGetValue(" Enabled", out var enabledVal) &&
                        enabledVal.ValueKind == JsonValueKind.Number &&
                        enabledVal.GetInt32() != 1)
                    {
                        existingCfg[" Enabled"] = JsonSerializer.SerializeToElement(1);
                    }

                    jsonObj[pluginKey] = JsonSerializer.SerializeToElement(existingCfg);
                }
            }
            else
            {
                jsonObj[pluginKey] = JsonSerializer.SerializeToElement(defaultConfig);
            }

            // 写回文件
            var json = JsonSerializer.Serialize(jsonObj, JsonOptions);
            File.WriteAllText(jsonPath, json);

            Debug.WriteLine($"[TelemetryConfig] LMU CustomPluginVariables.JSON 已更新: {jsonPath}");
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TelemetryConfig] LMU JSON 配置写入失败: {ex.Message}");
            return false;
        }
    }

    // ════════════════════════════════════════════════════════════════
    //  SCS 系列 (ETS2 / ATS)
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// ETS2 / ATS — 将 cwxyAETS2Telemetry.dll 复制到 Plugins\。
    /// Steam 模式 → {root}\bin\win_x64\plugins\；CustomPath 模式 → exe 同级 Plugins\。
    /// </summary>
    private static bool ApplyScsConfig(GameItem game)
    {
        if (game.LaunchMode == LaunchModeUdf.CustomPath)
        {
            if (string.IsNullOrWhiteSpace(game.LaunchPath) || !File.Exists(game.LaunchPath))
            {
                Debug.WriteLine("[TelemetryConfig] SCS 自定义路径无效，请先设置启动路径");
                return false;
            }

            var exeDir = Path.GetDirectoryName(game.LaunchPath)!;
            return CopyConfigFile("ETS2ATS/cwxyAETS2Telemetry.dll",
                Path.Combine(exeDir, "Plugins", "cwxyAETS2Telemetry.dll"));
        }

        var gameRoot = ResolveGameRoot(game);
        if (gameRoot == null)
        {
            Debug.WriteLine("[TelemetryConfig] SCS Steam 游戏根目录未找到");
            return false;
        }

        return CopyConfigFile("ETS2ATS/cwxyAETS2Telemetry.dll",
            Path.Combine(gameRoot, "bin", "win_x64", "plugins", "cwxyAETS2Telemetry.dll"));
    }

    // ════════════════════════════════════════════════════════════════
    //  F1 / DiRT 系列
    // ════════════════════════════════════════════════════════════════

    private static bool ApplyMotionConfig(string folder, ushort port, string? dirtTemplate = null)
    {
        const string filename = "hardware_settings_config.xml";
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "My Games", folder, "hardwaresettings", filename);
        try
        {
            if (!File.Exists(path) && (dirtTemplate == null || !CopyConfigFile($"{dirtTemplate}/{filename}", path)))
                return false;
            return ConfigureMotion(path, port, dirtTemplate != null);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TelemetryConfig] {folder} 配置失败: {ex.Message}");
            return false;
        }
    }

    internal static bool ConfigureMotion(string path, ushort port, bool dirt)
    {
        var doc = XDocument.Load(path, LoadOptions.PreserveWhitespace);
        var motion = doc.Root?.Element(dirt ? "motion_platform" : "motion");
        if (motion == null) return false;
        var udp = motion.Element("udp");
        if (udp == null)
        {
            if (!dirt) return false;
            udp = new XElement("udp");
            motion.Add(udp);
        }
        // F1 25 / 26 共用该文件，保留玩家在游戏里选择的数据格式。
        udp.SetAttributeValue("enabled", "true");
        udp.SetAttributeValue("port", port);
        if (dirt)
        {
            udp.SetAttributeValue("extradata", 3);
            udp.SetAttributeValue("ip", "127.0.0.1");
            udp.SetAttributeValue("delay", 1);
        }
        doc.Save(path, SaveOptions.DisableFormatting);
        return true;
    }

    // ════════════════════════════════════════════════════════════════
    //  WRCG
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// WRC Generations — 在 Documents\My Games\WRCG\UserSettings.cfg 中设置 UDP 遥测参数。
    /// 文件不存在则返回 false；已存在的参数更新值，不存在则追加。
    /// </summary>
    private static bool ApplyWrcgConfig(ushort port)
    {
        var documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var configPath = Path.Combine(documentsPath, "My Games", "WRCG", "UserSettings.cfg");

        if (!File.Exists(configPath))
        {
            Debug.WriteLine($"[TelemetryConfig] WRCG 配置文件不存在: {configPath}");
            return false;
        }

        var settings = new Dictionary<string, string>
        {
            ["WRC.Telemetry.EnableTelemetry"] = "true",
            ["WRC.Telemetry.TelemetryAdress"] = "\"127.0.0.1\"",
            ["WRC.Telemetry.TelemetryPort"] = port.ToString(),
            ["WRC.Telemetry.TelemetryRate"] = "60",
        };

        try
        {
            var lines = File.ReadAllLines(configPath).ToList();
            var keysFound = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            for (int i = 0; i < lines.Count; i++)
            {
                foreach (var kv in settings)
                {
                    if (lines[i].TrimStart().StartsWith(kv.Key, StringComparison.OrdinalIgnoreCase))
                    {
                        lines[i] = $"{kv.Key} = {kv.Value};";
                        keysFound.Add(kv.Key);
                        break;
                    }
                }
            }

            foreach (var kv in settings)
            {
                if (!keysFound.Contains(kv.Key))
                    lines.Add($"{kv.Key} = {kv.Value};");
            }

            File.WriteAllLines(configPath, lines);
            Debug.WriteLine($"[TelemetryConfig] WRCG UDP 遥测配置已更新: {configPath}");
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TelemetryConfig] WRCG 配置修改失败: {ex.Message}");
            return false;
        }
    }

    // ════════════════════════════════════════════════════════════════
    //  WRC 8 / 9 / 10
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// WRC 8/9/10 — 将 WrcInjectionPayload.dll 复制到游戏根目录并执行 DLL 替换。
    /// </summary>
    private static bool ApplyWrcConfig(GameItem game)
    {
        var gameRoot = ResolveGameRoot(game);
        if (gameRoot == null)
        {
            Debug.WriteLine("[TelemetryConfig] WRC 游戏根目录未找到，请先设置自定义启动路径或通过 Steam 安装");
            return false;
        }

        var originalDll = Path.Combine(gameRoot, "PhysXCooking64_s.dll");
        var backupDll = Path.Combine(gameRoot, "PhysXCooking64_s_org.dll");
        var injectionDll = Path.Combine(gameRoot, "WrcInjectionPayload.dll");

        try
        {
            // 1. 检查原始 DLL 存在
            if (!File.Exists(originalDll))
            {
                Debug.WriteLine($"[TelemetryConfig] WRC PhysXCooking64_s.dll 未找到: {originalDll}");
                return false;
            }

            // 2. 复制插件到游戏根目录
            if (!CopyConfigFile("wrc8910/WrcInjectionPayload.dll", injectionDll))
                return false;

            // 3. 如果已有备份 → 先还原（移除之前的补丁）
            if (File.Exists(backupDll))
            {
                Debug.WriteLine("[TelemetryConfig] 检测到之前的补丁，正在还原");
                File.Copy(backupDll, originalDll, overwrite: true);
            }

            // 4. 备份原始 DLL
            File.Copy(originalDll, backupDll, overwrite: true);

            // 5. 替换为注入 DLL
            File.Copy(injectionDll, originalDll, overwrite: true);

            Debug.WriteLine($"[TelemetryConfig] WRC 遥测补丁安装成功: {gameRoot}");
            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TelemetryConfig] WRC 遥测补丁安装失败: {ex.Message}");
            return false;
        }
    }

    // ════════════════════════════════════════════════════════════════
    //  EA WRC
    // ════════════════════════════════════════════════════════════════

    /// <summary>
    /// EA WRC — 部署遥测配置文件到 Documents\My Games\WRC\telemetry\。
    /// </summary>
    private static bool ApplyEaWrcConfig(ushort port)
    {
        var documentsPath = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var telemetryDir = Path.Combine(documentsPath, "My Games", "WRC", "telemetry");
        var configPath = Path.Combine(telemetryDir, "config.json");
        var udpDir = Path.Combine(telemetryDir, "udp");

        try
        {
            // 1. config.json 不存在 → 从内置模板复制整个文件
            if (!File.Exists(configPath))
            {
                Directory.CreateDirectory(telemetryDir);
                if (!CopyConfigFile("eawrc/config.json", configPath))
                    return false;
            }

            // 2. udp 目录处理
            if (!Directory.Exists(udpDir))
            {
                // udp 目录不存在 → 创建目录，并复制 custom1.json 和 wrc_cwyx.json
                Directory.CreateDirectory(udpDir);
                if (!CopyConfigFile("eawrc/custom1.json", Path.Combine(udpDir, "custom1.json")))
                    return false;
                if (!CopyConfigFile("eawrc/wrc_cwyx.json", Path.Combine(udpDir, "wrc_cwyx.json")))
                    return false;
            }
            else
            {
                // udp 目录已存在 → 补缺
                if (!File.Exists(Path.Combine(udpDir, "custom1.json")))
                {
                    if (!CopyConfigFile("eawrc/custom1.json", Path.Combine(udpDir, "custom1.json")))
                        return false;
                }
                if (!CopyConfigFile("eawrc/wrc_cwyx.json", Path.Combine(udpDir, "wrc_cwyx.json")))
                    return false;
            }

            return ConfigureEaWrcPackets(configPath, port);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[TelemetryConfig] EA WRC 配置部署失败: {ex.Message}");
            return false;
        }
    }

    /// <summary>补齐本应用的本机输出，不改动其他插件或远端目标。</summary>
    internal static bool ConfigureEaWrcPackets(string path, ushort port)
    {
        var config = JsonNode.Parse(File.ReadAllText(path));
        var template = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "Assets", "TelemetryConfigs", "eawrc", "config.json")));
        if (config?["udp"]?["packets"] is not JsonArray packets ||
            template?["udp"]?["packets"] is not JsonArray defaults) return false;

        foreach (var entry in defaults.OfType<JsonObject>().Where(p => (string?)p["structure"] == "wrc_cwyx"))
        {
            var name = (string?)entry["packet"];
            var current = packets.OfType<JsonObject>().FirstOrDefault(p =>
                (string?)p["structure"] == "wrc_cwyx" && (string?)p["packet"] == name &&
                (string?)p["ip"] == "127.0.0.1");
            if (current == null)
            {
                current = entry.DeepClone().AsObject();
                packets.Add(current);
            }
            current["port"] = (int)port;
            if (name == "session_update") current["bEnabled"] = true;
        }
        File.WriteAllText(path, config.ToJsonString(JsonOptions));
        return true;
    }
}
