using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace HITAPEX.Models;

/// <summary>
/// 固件组件标识，对应接口的 component_key 字段。
/// 接口未来可能扩展新组件，客户端对未知值应做兜底处理。
/// </summary>
public static class FirmwareComponent
{
    /// <summary>主控芯片（基座主控、面盘、踏板的主固件）</summary>
    public const string MainController = "main_controller";
    /// <summary>基座蓝牙芯片</summary>
    public const string Bluetooth = "bluetooth";
}

/// <summary>
/// 推荐固件版本信息，对应 GET /api/firmware-versions 返回的单条记录。
/// 一条记录表示某设备某个组件的一个推荐版本，主控与蓝牙独立维护版本号。
/// </summary>
public class FirmwareVersionInfo
{
    /// <summary>Strapi 文档标识（用于定位记录，不是版本号）</summary>
    [JsonPropertyName("documentId")]
    public string DocumentId { get; set; } = "";

    /// <summary>设备名称，未配置时为 null</summary>
    [JsonPropertyName("device_name")]
    public string? DeviceName { get; set; }

    /// <summary>产品 ID（十六进制字符串，原样匹配）</summary>
    [JsonPropertyName("pid")]
    public string Pid { get; set; } = "";

    /// <summary>供应商 ID（十六进制字符串，原样匹配）</summary>
    [JsonPropertyName("vid")]
    public string Vid { get; set; } = "";

    /// <summary>组件标识，当前枚举 main_controller / bluetooth</summary>
    [JsonPropertyName("component_key")]
    public string ComponentKey { get; set; } = "";

    /// <summary>推荐版本号（不要按普通字符串判断新旧）</summary>
    [JsonPropertyName("version")]
    public string Version { get; set; } = "";

    /// <summary>是否为推荐版本（该接口返回值恒为 true）</summary>
    [JsonPropertyName("is_recommended")]
    public bool IsRecommended { get; set; }

    /// <summary>中文富文本更新日志</summary>
    [JsonPropertyName("update_log_zh")]
    public string? UpdateLogZh { get; set; }

    /// <summary>英文富文本更新日志</summary>
    [JsonPropertyName("update_log_en")]
    public string? UpdateLogEn { get; set; }

    /// <summary>升级文件列表（字段名为单数，值为数组）</summary>
    [JsonPropertyName("update_file")]
    public List<FirmwareFileInfo> UpdateFiles { get; set; } = new();

    /// <summary>是否为主控芯片固件</summary>
    public bool IsMainController =>
        string.Equals(ComponentKey, FirmwareComponent.MainController, StringComparison.OrdinalIgnoreCase);

    /// <summary>是否为蓝牙芯片固件</summary>
    public bool IsBluetooth =>
        string.Equals(ComponentKey, FirmwareComponent.Bluetooth, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 按界面语言选择更新日志，缺少对应语言时回退到另一种语言。
    /// </summary>
    public string GetUpdateLog(bool preferChinese)
    {
        var primary = preferChinese ? UpdateLogZh : UpdateLogEn;
        var fallback = preferChinese ? UpdateLogEn : UpdateLogZh;
        return string.IsNullOrWhiteSpace(primary) ? fallback ?? "" : primary;
    }

    /// <summary>
    /// 核心标识正则：core1 / core2，前后必须是分隔符（_ - .）或字符串边界。
    /// 用于排除 core10、core1x 等误命中。
    /// </summary>
    private static readonly Regex CoreTokenRegex = new(
        @"(?:^|[_\-.])core([12])(?:$|[_\-.])",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>
    /// 严格解析主控双核固件文件（协议 6.3：核心1、核心2 各一个文件）。
    /// 要求恰好 2 个文件，且文件名分别带唯一的核心标识，例如：
    /// A1_Base_Main_Core1_v1.2.0.bin / A1_Base_Main_Core2_v1.2.0.bin。
    /// </summary>
    /// <param name="core1">核心1固件文件</param>
    /// <param name="core2">核心2固件文件</param>
    /// <param name="error">校验失败原因（成功时为空）</param>
    /// <returns>文件配置是否合规</returns>
    public bool TryGetMainControllerFiles(
        out FirmwareFileInfo? core1, out FirmwareFileInfo? core2, out string error)
    {
        core1 = null;
        core2 = null;
        error = "";

        if (UpdateFiles.Count != 2)
        {
            error = $"主控固件必须包含 2 个文件（core1、core2），实际 {UpdateFiles.Count} 个: {DescribeFiles()}";
            return false;
        }

        var core1Matches = UpdateFiles.Where(f => MatchesCoreToken(f, 1)).ToList();
        var core2Matches = UpdateFiles.Where(f => MatchesCoreToken(f, 2)).ToList();

        if (core1Matches.Count != 1 || core2Matches.Count != 1)
        {
            error = $"主控固件文件名必须分别带 core1 / core2 标识: {DescribeFiles()}";
            return false;
        }

        if (string.IsNullOrWhiteSpace(core1Matches[0].Url) || string.IsNullOrWhiteSpace(core2Matches[0].Url))
        {
            error = $"主控固件文件缺少下载地址: {DescribeFiles()}";
            return false;
        }

        if (!FirmwareFileInfo.HasValidSha256(core1Matches[0]) ||
            !FirmwareFileInfo.HasValidSha256(core2Matches[0]))
        {
            error = $"主控固件文件缺少有效的 sha256 校验值: {DescribeFiles()}";
            return false;
        }

        core1 = core1Matches[0];
        core2 = core2Matches[0];
        return true;
    }

    /// <summary>
    /// 严格解析单文件组件（蓝牙芯片 / 面盘 / 踏板）：必须恰好 1 个文件。
    /// </summary>
    /// <param name="file">固件文件</param>
    /// <param name="error">校验失败原因（成功时为空）</param>
    /// <returns>文件配置是否合规</returns>
    public bool TryGetSingleFile(out FirmwareFileInfo? file, out string error)
    {
        file = null;
        error = "";

        if (UpdateFiles.Count != 1)
        {
            error = $"该组件必须包含 1 个固件文件，实际 {UpdateFiles.Count} 个: {DescribeFiles()}";
            return false;
        }

        if (string.IsNullOrWhiteSpace(UpdateFiles[0].Url))
        {
            error = $"固件文件缺少下载地址: {DescribeFiles()}";
            return false;
        }

        if (!FirmwareFileInfo.HasValidSha256(UpdateFiles[0]))
        {
            error = $"固件文件缺少有效的 sha256 校验值: {DescribeFiles()}";
            return false;
        }

        file = UpdateFiles[0];
        return true;
    }

    /// <summary>判断文件是否带指定核心的标识（同时检查文件名与 URL 中的文件名）。</summary>
    private static bool MatchesCoreToken(FirmwareFileInfo file, int coreIndex)
    {
        var urlFileName = GetUrlFileName(file.Url);
        return ContainsCoreToken(file.Name, coreIndex) || ContainsCoreToken(urlFileName, coreIndex);
    }

    private static bool ContainsCoreToken(string? text, int coreIndex) =>
        !string.IsNullOrWhiteSpace(text) &&
        CoreTokenRegex.Matches(text).Any(m => m.Groups[1].Value == coreIndex.ToString());

    private static string GetUrlFileName(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "";
        var index = url.LastIndexOf('/');
        return index >= 0 ? url[(index + 1)..] : url;
    }

    /// <summary>拼接文件名列表，用于配置异常日志。</summary>
    private string DescribeFiles() =>
        UpdateFiles.Count == 0 ? "(无文件)" : string.Join(", ", UpdateFiles.Select(f => f.Name));

    /// <summary>返回固件版本信息摘要字符串</summary>
    public override string ToString() =>
        $"[{DeviceName}] {ComponentKey} VID={Vid} PID={Pid} v{Version} files={UpdateFiles.Count}";
}

/// <summary>
/// 升级文件信息，对应接口 update_file 数组中的单个文件。
/// </summary>
public class FirmwareFileInfo
{
    /// <summary>媒体文件标识</summary>
    [JsonPropertyName("id")]
    public int Id { get; set; }

    /// <summary>媒体库文件名（文件与芯片的对应关系由客户端与硬件侧约定）</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>文件扩展名，如 ".bin"</summary>
    [JsonPropertyName("ext")]
    public string? Ext { get; set; }

    /// <summary>文件 MIME 类型</summary>
    [JsonPropertyName("mime")]
    public string Mime { get; set; } = "";

    /// <summary>文件大小，单位 KB</summary>
    [JsonPropertyName("size")]
    public double Size { get; set; }

    /// <summary>文件地址，可能是绝对地址或 /uploads/... 相对地址</summary>
    [JsonPropertyName("url")]
    public string Url { get; set; } = "";

    /// <summary>文件原始字节的 SHA-256（64 个小写十六进制字符），null 表示后端尚未生成</summary>
    [JsonPropertyName("sha256")]
    public string? Sha256 { get; set; }

    /// <summary>sha256 是否为 64 位十六进制字符串</summary>
    public static bool HasValidSha256(FirmwareFileInfo file)
    {
        var value = file.Sha256?.Trim();
        return value is { Length: 64 } && value.All(Uri.IsHexDigit);
    }

    /// <summary>返回文件名摘要</summary>
    public override string ToString() => $"{Name} ({Size} KB)";
}

/// <summary>
/// 固件列表接口响应信封（Strapi 列表格式）。
/// </summary>
public class FirmwareApiResponse
{
    /// <summary>推荐固件列表，可为空；空表示没有可提供的推荐固件</summary>
    [JsonPropertyName("data")]
    public List<FirmwareVersionInfo> Data { get; set; } = new();
}
