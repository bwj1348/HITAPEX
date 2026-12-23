using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace HITAPEX.Services;

/// <summary>交付表表示游戏能力。运行时字段可用性由每帧的掩码决定。</summary>
public static class TelemetrySupportService
{
    // F1 25 和 26 共用启动入口，原有 28 项在两个格式下的支持情况相同。
    private static readonly Dictionary<string, int> GameColumns = new()
    {
        ["ac"] = 244210,
        ["acc"] = 805550,
        ["ac evo"] = 3058630,
        ["ac rally"] = 3917090,
        ["F1 22"] = 1692250,
        ["F1 23"] = 2108330,
        ["F1 24"] = 2488620,
        ["F1 25"] = 3059520,
        ["Forza Motorsport"] = 2440510,
        ["FH4"] = 1293830,
        ["FH5"] = 1551360,
        ["FH6"] = 2483190,
        ["lmu"] = 2399420,
        ["rf2"] = 365960,
        ["Dirt4"] = 421020,
        ["DirtRally2"] = 690790,
        ["eawrc"] = 1849250,
        ["iracing"] = 266410,
        ["RaceRoom Racing Experience"] = 211500,
        ["Automobilista 2"] = 1066890,
        ["Project CARS 2"] = 378860,
        ["Project CARS 3"] = 958400,
        ["Richard Burns Rally"] = 22,
        ["Euro Truck Simulator 2"] = 227300,
        ["American Truck Simulator"] = 270880,
        ["Live For Speed"] = 25,
        ["BeamNG.drive"] = 284160,
        ["WRC 8"] = 1004750,
        ["WRC 9"] = 1267540,
        ["WRC 10"] = 1462810,
        ["WRC Generations"] = 1953520,
        ["Project Motor Racing"] = 299970,
        ["Rennsport"] = 2077750,
        ["Wreckfest 2"] = 1203190,
    };

    private static readonly Dictionary<string, Dictionary<string, bool>> Matrix = LoadMatrix();

    public static IReadOnlyDictionary<string, bool>? Load(int gameId, bool f1Format2026 = false)
    {
        var column = f1Format2026 && gameId == (int)TelemetryAPI.GameId.F1_2025
            ? "F1 26"
            : GameColumns.FirstOrDefault(pair => pair.Value == gameId).Key;
        return column == null ? null : Matrix.GetValueOrDefault(column);
    }

    private static Dictionary<string, Dictionary<string, bool>> LoadMatrix()
    {
        try
        {
            using var stream = typeof(TelemetrySupportService).Assembly.GetManifestResourceStream("TelemetrySupport.csv")
                ?? throw new InvalidDataException("缺少遥测支持表");
            // Automobilista 2 的引号内含换行。按实际列号读取，不能先删除空列。
            using var csv = new TextFieldParser(stream, Encoding.UTF8);
            csv.SetDelimiters(",");
            var headers = csv.ReadFields() ?? throw new InvalidDataException("遥测支持表无表头");
            var columns = headers.Select((value, index) => (Name: value.Trim(), Index: index))
                .Skip(1).Where(c => c.Name.Length > 0).ToArray();
            var result = columns.ToDictionary(c => c.Name, _ => new Dictionary<string, bool>());
            while (!csv.EndOfData)
            {
                var row = csv.ReadFields();
                if (row == null || string.IsNullOrWhiteSpace(row[0])) continue;
                foreach (var (name, index) in columns)
                    result[name][row[0].Trim()] = index < row.Length && row[index].Trim() is "支持" or "部分支持";
            }
            return result;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or MalformedLineException or ArgumentException)
        {
            Debug.WriteLine($"[Telemetry] 读取遥测支持表失败: {ex.Message}");
            return [];
        }
    }
}
