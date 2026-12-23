using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using HITAPEX.Models.Usb;
using HITAPEX.Views.DeviceParameters;

namespace HITAPEX.Services.Data.Api;

/// <summary>
/// 官方预设 API 服务。
/// 列表接口只返回 <c>preset_file</c> 文件信息，预设内容需下载文件后解析 JSON；
/// 设备归属通过查询条件（关联设备的 vid/pid）确定，因此按 DeviceRegistry 逐个设备查询。
/// </summary>
/// <remarks>
/// 查询：GET /api/device-presets?filters[device][vid][$eq]=..&amp;filters[device][pid][$eq]=..
///       &amp;populate[preset_file]=true&amp;pagination[page]=N&amp;pagination[pageSize]=100&amp;sort[0]=documentId:asc
/// 下载：对文件原始字节校验 SHA-256，一致后才解析；缺少校验值视为不可用。
/// </remarks>
public class DevicePresetApiService
{
    private const int PageSize = 100;
    private const int MaxPages = 50;

    private static readonly HttpClient FileClient = new() { Timeout = TimeSpan.FromSeconds(30) };

    private static readonly JsonSerializerOptions PresetJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly ApiClient _apiClient = new(ApiEnvironment.ApiBaseUrl, ApiEnvironment.ApiToken);

    /// <summary>
    /// 拉取所有设备的官方预设列表（仅元数据与文件信息，不含文件内容）。
    /// 任一设备查询失败时仍返回已成功设备的结果，通过 <see cref="OfficialPresetFetchResult.AllRequestsSucceeded"/> 标记完整性。
    /// </summary>
    /// <returns>全部设备都查询失败时返回 null</returns>
    public async Task<OfficialPresetFetchResult?> FetchPresetsAsync(CancellationToken ct = default)
    {
        var records = new List<OfficialPresetRecord>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int queried = 0, failed = 0;

        foreach (var descriptor in DeviceRegistry.Devices)
        {
            ct.ThrowIfCancellationRequested();

            var items = await FetchDevicePresetsAsync(descriptor, ct);
            queried++;

            if (items == null)
            {
                failed++;
                continue;
            }

            foreach (var item in items)
            {
                var key = item.DocumentId ?? item.Name ?? string.Empty;
                if (key.Length == 0 || !seen.Add(key)) continue;

                records.Add(new OfficialPresetRecord
                {
                    DocumentId = item.DocumentId,
                    Name = item.Name,
                    PublishedAt = item.PublishedAt,
                    Sha256 = item.PresetFile?.Sha256,
                    FileUrl = item.PresetFile?.Url,
                    DeviceType = descriptor.DeviceType,
                    DeviceName = descriptor.ModelName
                });
            }
        }

        if (queried > 0 && failed == queried)
        {
            Debug.WriteLine("[DevicePresetApi] 所有设备的预设查询均失败");
            return null;
        }

        Debug.WriteLine(
            $"[DevicePresetApi] 获取到 {records.Count} 条预设（失败设备 {failed}/{queried}）");

        return new OfficialPresetFetchResult
        {
            Records = records,
            AllRequestsSucceeded = failed == 0
        };
    }

    /// <summary>
    /// 下载并解析单个预设文件：校验 SHA-256 通过后才解析 JSON。
    /// 校验失败、缺少校验值、下载失败或解析失败均返回 null。
    /// </summary>
    /// <param name="fileUrl">preset_file.url</param>
    /// <param name="expectedSha256">preset_file.sha256</param>
    /// <param name="fallbackName">列表中的预设名称，文件内缺少 name 时使用</param>
    /// <param name="deviceType">查询条件对应的设备类型</param>
    /// <param name="deviceName">查询条件对应的设备型号，文件内缺少设备名称时作为兜底</param>
    public async Task<PresetItem?> DownloadPresetAsync(
        string? fileUrl,
        string? expectedSha256,
        string? fallbackName,
        DeviceType deviceType,
        string? deviceName = null,
        CancellationToken ct = default)
    {
        if (!IsValidSha256(expectedSha256))
        {
            Debug.WriteLine($"[DevicePresetApi] 预设缺少有效 sha256，跳过: {fallbackName}");
            return null;
        }

        var url = ResolveFileUrl(fileUrl);
        if (url == null)
        {
            Debug.WriteLine($"[DevicePresetApi] 预设文件地址无效: {fileUrl}");
            return null;
        }

        byte[] data;
        try
        {
            using var response = await FileClient.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
            {
                Debug.WriteLine($"[DevicePresetApi] 预设下载失败 HTTP {(int)response.StatusCode}: {url}");
                return null;
            }

            data = await response.Content.ReadAsByteArrayAsync(ct);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[DevicePresetApi] 预设下载异常: {ex.Message}");
            return null;
        }

        var actual = Convert.ToHexString(SHA256.HashData(data));
        if (!string.Equals(actual, expectedSha256!.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            Debug.WriteLine($"[DevicePresetApi] 预设校验失败: {url}");
            return null;
        }

        return ParsePreset(data, fallbackName, deviceType, deviceName);
    }

    // ════════════════════════════════════════════════════════════════
    //  内部实现
    // ════════════════════════════════════════════════════════════════

    /// <summary>按单个设备的 VID/PID 分页拉取全部预设条目；任一分页失败返回 null。</summary>
    private async Task<List<DevicePresetApiItem>?> FetchDevicePresetsAsync(
        DeviceDescriptor descriptor, CancellationToken ct)
    {
        var vid = descriptor.NormalMode.Vid.ToString("X4");
        var pid = descriptor.NormalMode.Pid.ToString("X4");
        var items = new List<DevicePresetApiItem>();

        for (var page = 1; page <= MaxPages; page++)
        {
            var endpoint =
                $"/api/device-presets?filters[device][vid][$eq]={vid}" +
                $"&filters[device][pid][$eq]={pid}" +
                "&populate[preset_file]=true" +
                $"&pagination[page]={page}" +
                $"&pagination[pageSize]={PageSize}" +
                "&sort[0]=documentId:asc";

            var result = await _apiClient.GetAsync<DevicePresetApiResponse>(endpoint, ct);
            if (!result.IsSuccess || result.Data?.Data == null)
            {
                Debug.WriteLine(
                    $"[DevicePresetApi] 查询 {descriptor.ModelName} 预设失败: {result.ErrorMessage}");
                return null;
            }

            items.AddRange(result.Data.Data);

            var pageCount = result.Data.Meta?.Pagination?.PageCount ?? 1;
            if (result.Data.Data.Count == 0 || page >= pageCount) break;
        }

        return items;
    }

    /// <summary>解析预设文件 JSON。兼容 { preset: {...} } / { data: {...} } 包装。</summary>
    private static PresetItem? ParsePreset(
        byte[] data, string? fallbackName, DeviceType deviceType, string? fallbackDeviceName = null)
    {
        try
        {
            using var doc = JsonDocument.Parse(data);
            var root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.Object)
            {
                if (TryGetProperty(root, "preset", out var presetNode) &&
                    presetNode.ValueKind == JsonValueKind.Object)
                {
                    root = presetNode;
                }
                else if (TryGetProperty(root, "data", out var dataNode) &&
                         dataNode.ValueKind == JsonValueKind.Object)
                {
                    root = dataNode;
                }
            }

            if (root.ValueKind != JsonValueKind.Object)
            {
                Debug.WriteLine("[DevicePresetApi] 预设文件不是 JSON 对象");
                return null;
            }

            var preset = new PresetItem
            {
                DeviceType = deviceType,
                IsPersonal = false
            };

            var name = TryGetProperty(root, "name", out var nameNode) &&
                       nameNode.ValueKind == JsonValueKind.String
                ? nameNode.GetString()?.Trim()
                : null;
            preset.Name = string.IsNullOrWhiteSpace(name)
                ? (fallbackName ?? "官方预设")
                : name;

            // 设备名称：优先取文件内 deviceName，其次兼容 deviceModelName，最后回退查询设备型号
            var deviceName = TryGetProperty(root, "deviceName", out var deviceNameNode) &&
                             deviceNameNode.ValueKind == JsonValueKind.String
                ? deviceNameNode.GetString()?.Trim()
                : null;
            if (string.IsNullOrWhiteSpace(deviceName) &&
                TryGetProperty(root, "deviceModelName", out var modelNameNode) &&
                modelNameNode.ValueKind == JsonValueKind.String)
            {
                deviceName = modelNameNode.GetString()?.Trim();
            }
            preset.DeviceName = string.IsNullOrWhiteSpace(deviceName)
                ? (fallbackDeviceName ?? string.Empty)
                : deviceName;

            if (TryGetProperty(root, "games", out var gamesNode) &&
                gamesNode.ValueKind == JsonValueKind.Array)
            {
                foreach (var game in gamesNode.EnumerateArray())
                {
                    if (game.ValueKind == JsonValueKind.String)
                    {
                        var value = game.GetString();
                        if (!string.IsNullOrWhiteSpace(value)) preset.Games.Add(value);
                    }
                    else if (game.ValueKind == JsonValueKind.Object &&
                             TryGetProperty(game, "name", out var gameName) &&
                             gameName.ValueKind == JsonValueKind.String)
                    {
                        var value = gameName.GetString();
                        if (!string.IsNullOrWhiteSpace(value)) preset.Games.Add(value);
                    }
                }
            }

            if (TryGetProperty(root, "pedalParameters", out var pedal))
                preset.PedalParameters = pedal.Deserialize<PedalPresetSnapshot>(PresetJsonOptions);
            if (TryGetProperty(root, "wheelParameters", out var wheel))
                preset.WheelParameters = wheel.Deserialize<WheelPresetSnapshot>(PresetJsonOptions);
            if (TryGetProperty(root, "baseParameters", out var baseParams))
                preset.BaseParameters = baseParams.Deserialize<BasePresetSnapshot>(PresetJsonOptions);

            return preset;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[DevicePresetApi] 预设文件解析失败: {ex.Message}");
            return null;
        }
    }

    /// <summary>忽略大小写读取属性。</summary>
    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }

    /// <summary>绝对地址直接使用；/uploads/... 相对后端站点根解析（不拼 /api）。</summary>
    private static string? ResolveFileUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;

        if (Uri.TryCreate(url, UriKind.Absolute, out var absolute))
            return absolute.ToString();

        return ApiEnvironment.MediaBaseUrl + (url.StartsWith('/') ? url : "/" + url);
    }

    /// <summary>校验 SHA-256 是否为 64 位十六进制。</summary>
    private static bool IsValidSha256(string? value)
    {
        var trimmed = value?.Trim();
        return trimmed is { Length: 64 } && trimmed.All(Uri.IsHexDigit);
    }
}

// ════════════════════════════════════════════════════════════════
//  查询结果 / 缓存模型
// ════════════════════════════════════════════════════════════════

/// <summary>官方预设列表查询结果。</summary>
public class OfficialPresetFetchResult
{
    /// <summary>各设备查询合并去重后的预设记录</summary>
    public List<OfficialPresetRecord> Records { get; init; } = [];

    /// <summary>是否所有设备都查询成功（部分失败时不应删除本地旧预设）</summary>
    public bool AllRequestsSucceeded { get; init; }
}

/// <summary>单条官方预设的元数据与文件信息（不含文件内容）。</summary>
public class OfficialPresetRecord
{
    public string? DocumentId { get; init; }
    public string? Name { get; init; }
    public string? PublishedAt { get; init; }
    public string? Sha256 { get; init; }
    public string? FileUrl { get; init; }
    public DeviceType DeviceType { get; init; }
    public string? DeviceName { get; init; }
}

/// <summary>列表接口顶层响应。</summary>
public class DevicePresetApiResponse
{
    [JsonPropertyName("data")]
    public List<DevicePresetApiItem> Data { get; set; } = [];

    [JsonPropertyName("meta")]
    public DevicePresetApiMeta? Meta { get; set; }
}

public class DevicePresetApiMeta
{
    [JsonPropertyName("pagination")]
    public DevicePresetPagination? Pagination { get; set; }
}

public class DevicePresetPagination
{
    [JsonPropertyName("page")]
    public int Page { get; set; }

    [JsonPropertyName("pageSize")]
    public int PageSize { get; set; }

    [JsonPropertyName("pageCount")]
    public int PageCount { get; set; }

    [JsonPropertyName("total")]
    public int Total { get; set; }
}

/// <summary>单条预设条目（仅列表字段）。</summary>
public class DevicePresetApiItem
{
    [JsonPropertyName("documentId")]
    public string? DocumentId { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("publishedAt")]
    public string? PublishedAt { get; set; }

    [JsonPropertyName("preset_file")]
    public PresetFileInfo? PresetFile { get; set; }
}

/// <summary>preset_file 文件对象。</summary>
public class PresetFileInfo
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("ext")]
    public string? Ext { get; set; }

    [JsonPropertyName("mime")]
    public string? Mime { get; set; }

    /// <summary>Strapi 媒体库大小，单位 KB</summary>
    [JsonPropertyName("size")]
    public double Size { get; set; }

    [JsonPropertyName("url")]
    public string? Url { get; set; }

    [JsonPropertyName("sha256")]
    public string? Sha256 { get; set; }
}

/// <summary>带版本标识的预设条目，用于官方预设本地缓存读写。</summary>
public class DevicePresetEntry
{
    /// <summary>Strapi 文档标识；旧缓存可能为空，此时按名称匹配</summary>
    public string? DocumentId { get; set; }

    /// <summary>文件 SHA-256，用于判断内容是否变化，避免重复下载</summary>
    public string? Sha256 { get; set; }

    public string? PublishedAt { get; set; }

    public PresetItem Preset { get; set; } = new();
}

/// <summary>本地缓存文件顶层结构。</summary>
public class OfficialCacheFile
{
    public List<DevicePresetEntry> Presets { get; set; } = [];
}
