using System.Text.Json.Serialization;

namespace HITAPEX.Models;

/// <summary>
/// 客户端安装包信息（对应 Strapi /api/ClientInstallers 返回的单条记录）。
/// </summary>
public class ClientInstallerInfo
{
    /// <summary>Strapi 记录 ID</summary>
    [JsonPropertyName("id")]
    public int Id { get; set; }

    /// <summary>Strapi 文档 ID</summary>
    [JsonPropertyName("documentId")]
    public string DocumentId { get; set; } = "";

    /// <summary>版本更新日志</summary>
    [JsonPropertyName("log")]
    public string Log { get; set; } = "";

    /// <summary>安装包版本号，如 "1.0.0"</summary>
    [JsonPropertyName("version")]
    public string Version { get; set; } = "";

    /// <summary>记录创建时间</summary>
    [JsonPropertyName("createdAt")]
    public string CreatedAt { get; set; } = "";

    /// <summary>记录更新时间</summary>
    [JsonPropertyName("updatedAt")]
    public string UpdatedAt { get; set; } = "";

    /// <summary>记录发布时间</summary>
    [JsonPropertyName("publishedAt")]
    public string PublishedAt { get; set; } = "";

    /// <summary>地区语言代码</summary>
    [JsonPropertyName("locale")]
    public string? Locale { get; set; }

    /// <summary>是否为推荐版本（查询时按 is_recommended 过滤，故为 true）</summary>
    [JsonPropertyName("is_recommended")]
    public bool IsRecommended { get; set; }

    /// <summary>安装包文件信息</summary>
    [JsonPropertyName("installer")]
    public InstallerFileInfo? Installer { get; set; }

    /// <summary>
    /// 尝试将 Version 字符串解析为 System.Version 对象，解析失败返回 0.0.0.0。
    /// </summary>
    public System.Version ParsedVersion =>
        System.Version.TryParse(Version, out var v) ? v : new System.Version(0, 0, 0, 0);

    /// <summary>返回客户端安装包信息摘要字符串</summary>
    public override string ToString() => $"ClientInstaller v{Version} [{Installer?.Name}]";
}

/// <summary>
/// 安装包文件信息（Strapi upload 媒体字段）。
/// </summary>
public class InstallerFileInfo
{
    /// <summary>文件记录 ID</summary>
    [JsonPropertyName("id")]
    public int Id { get; set; }

    /// <summary>文件文档 ID</summary>
    [JsonPropertyName("documentId")]
    public string DocumentId { get; set; } = "";

    /// <summary>文件名</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>文件下载 URL</summary>
    [JsonPropertyName("url")]
    public string Url { get; set; } = "";

    /// <summary>文件扩展名，如 ".exe"</summary>
    [JsonPropertyName("ext")]
    public string Ext { get; set; } = "";

    /// <summary>文件 MIME 类型</summary>
    [JsonPropertyName("mime")]
    public string Mime { get; set; } = "";

    /// <summary>文件大小，单位 KB（Strapi 媒体库字段，不是字节数）</summary>
    [JsonPropertyName("size")]
    public double Size { get; set; }

    /// <summary>Strapi 文件命名哈希（由文件名生成，不是内容摘要，不用于校验）</summary>
    [JsonPropertyName("hash")]
    public string Hash { get; set; } = "";

    /// <summary>文件原始字节的 SHA-256（64 个小写十六进制字符），null 表示后端尚未生成</summary>
    [JsonPropertyName("sha256")]
    public string? Sha256 { get; set; }

    /// <summary>sha256 是否为 64 位十六进制字符串</summary>
    public static bool HasValidSha256(InstallerFileInfo? file)
    {
        var value = file?.Sha256?.Trim();
        return value is { Length: 64 } && value.All(Uri.IsHexDigit);
    }
}

/// <summary>
/// Strapi 风格 API 响应信封：/api/ClientInstallers 的顶层 JSON。
/// </summary>
public class ClientInstallerApiResponse
{
    /// <summary>客户端安装包信息列表</summary>
    [JsonPropertyName("data")]
    public List<ClientInstallerInfo> Data { get; set; } = new();

    /// <summary>分页元数据</summary>
    [JsonPropertyName("meta")]
    public ClientInstallerApiMeta? Meta { get; set; }
}

/// <summary>
/// 客户端安装包 API 响应元数据。
/// </summary>
public class ClientInstallerApiMeta
{
    /// <summary>分页信息</summary>
    [JsonPropertyName("pagination")]
    public ClientInstallerPagination? Pagination { get; set; }
}

/// <summary>
/// 客户端安装包 API 分页信息。
/// </summary>
public class ClientInstallerPagination
{
    /// <summary>当前页码</summary>
    [JsonPropertyName("page")]
    public int Page { get; set; }

    /// <summary>每页记录数</summary>
    [JsonPropertyName("pageSize")]
    public int PageSize { get; set; }

    /// <summary>总页数</summary>
    [JsonPropertyName("pageCount")]
    public int PageCount { get; set; }

    /// <summary>总记录数</summary>
    [JsonPropertyName("total")]
    public int Total { get; set; }
}
