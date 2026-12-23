using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using HITAPEX.Models;

namespace HITAPEX.Services.Data.Api;

/// <summary>
/// 推荐固件查询结果的业务状态，对应接口的错误码分类。
/// </summary>
public enum FirmwareQueryStatus
{
    /// <summary>查询成功（固件列表可能为空）</summary>
    Success,
    /// <summary>PID/VID 缺失、为空或格式不合法（SYSTEM_VALIDATION_ERROR / FIRMWARE_INVALID_QUERY）</summary>
    InvalidQuery,
    /// <summary>同一设备同一组件存在多个已发布推荐（FIRMWARE_RECOMMENDATION_CONFLICT）</summary>
    RecommendationConflict,
    /// <summary>命中限流（SYSTEM_RATE_LIMITED）</summary>
    RateLimited,
    /// <summary>服务端内部错误（SYSTEM_INTERNAL）</summary>
    ServerError,
    /// <summary>网络不可达、超时等无响应场景</summary>
    NetworkError
}

/// <summary>
/// 单次推荐固件查询结果。失败与"成功但列表为空"必须分别处理，
/// 失败不能记为"已是最新版本"。
/// </summary>
public class FirmwareQueryResult
{
    /// <summary>业务状态</summary>
    public FirmwareQueryStatus Status { get; init; }
    /// <summary>推荐固件列表（仅 Status=Success 时有效）</summary>
    public List<FirmwareVersionInfo> Firmwares { get; init; } = new();
    /// <summary>失败描述，用于日志</summary>
    public string? ErrorMessage { get; init; }
    /// <summary>限流倒计时秒数</summary>
    public int? RetryAfterSeconds { get; init; }

    /// <summary>查询是否成功</summary>
    public bool IsSuccess => Status == FirmwareQueryStatus.Success;

    /// <summary>主控芯片固件</summary>
    public FirmwareVersionInfo? MainController => Firmwares.FirstOrDefault(f => f.IsMainController);

    /// <summary>蓝牙芯片固件</summary>
    public FirmwareVersionInfo? Bluetooth => Firmwares.FirstOrDefault(f => f.IsBluetooth);
}

/// <summary>
/// 固件文件下载结果。哈希校验不通过时视为不可用，不得进入刷写流程。
/// </summary>
public class FirmwareDownloadResult
{
    /// <summary>固件二进制数据（成功的校验通过后才非空）</summary>
    public byte[]? Data { get; init; }
    /// <summary>是否下载并校验成功</summary>
    public bool IsSuccess => Data is { Length: > 0 };
    /// <summary>sha256 校验不通过，或后端未提供有效校验值</summary>
    public bool HashMismatch { get; init; }
    /// <summary>失败描述，用于日志</summary>
    public string? ErrorMessage { get; init; }
}

/// <summary>
/// 固件版本 API 服务 —— 按 VID/PID 查询推荐固件、解析文件下载地址、下载并校验固件二进制文件。
/// </summary>
/// <remarks>
/// 列表接口为 Strapi 集合接口，需要 API Token（Bearer 认证）；日志中英文同时返回，客户端按界面语言选择。
/// </remarks>
public class FirmwareApiService
{
    private readonly ApiClient _apiClient;

    /// <summary>初始化固件 API 服务</summary>
    public FirmwareApiService()
    {
        _apiClient = new ApiClient(ApiEnvironment.ApiBaseUrl, ApiEnvironment.ApiToken);
    }

    /// <summary>
    /// 查询指定设备的推荐固件列表。
    /// </summary>
    /// <param name="vid">USB 厂商 ID</param>
    /// <param name="pid">USB 产品 ID</param>
    /// <param name="ct">取消令牌</param>
    public async Task<FirmwareQueryResult> GetRecommendedAsync(int vid, int pid, CancellationToken ct = default)
    {
        var vidHex = vid.ToString("X4");
        var pidHex = pid.ToString("X4");
        var endpoint =
            "/api/firmware-versions?filters[is_recommended][$eq]=true" +
            $"&filters[device][vid][$eq]={Uri.EscapeDataString(vidHex)}" +
            $"&filters[device][pid][$eq]={Uri.EscapeDataString(pidHex)}" +
            "&populate[update_file]=true";

        Debug.WriteLine($"[FirmwareApi] 查询推荐固件: VID={vidHex} PID={pidHex}");

        var result = await _apiClient.GetAsync<FirmwareApiResponse>(endpoint, ct);

        if (result.IsSuccess)
        {
            if (result.Data == null)
            {
                Debug.WriteLine("[FirmwareApi] 接口返回数据为空");
                return new FirmwareQueryResult
                {
                    Status = FirmwareQueryStatus.ServerError,
                    ErrorMessage = "固件接口返回数据为空"
                };
            }

            var firmwares = result.Data.Data;
            Debug.WriteLine($"[FirmwareApi] 获取到 {firmwares.Count} 条推荐固件");
            foreach (var fw in firmwares)
                Debug.WriteLine($"[FirmwareApi]   {fw}");

            return new FirmwareQueryResult
            {
                Status = FirmwareQueryStatus.Success,
                Firmwares = firmwares
            };
        }

        var status = result.ErrorCode switch
        {
            "SYSTEM_VALIDATION_ERROR" => FirmwareQueryStatus.InvalidQuery,
            "FIRMWARE_INVALID_QUERY" => FirmwareQueryStatus.InvalidQuery,
            "FIRMWARE_RECOMMENDATION_CONFLICT" => FirmwareQueryStatus.RecommendationConflict,
            "SYSTEM_RATE_LIMITED" => FirmwareQueryStatus.RateLimited,
            "SYSTEM_INTERNAL" => FirmwareQueryStatus.ServerError,
            _ => result.StatusCode switch
            {
                400 => FirmwareQueryStatus.InvalidQuery,
                429 => FirmwareQueryStatus.RateLimited,
                500 => FirmwareQueryStatus.ServerError,
                null => FirmwareQueryStatus.NetworkError,
                _ => FirmwareQueryStatus.ServerError
            }
        };

        Debug.WriteLine($"[FirmwareApi] 查询失败: status={status}, code={result.ErrorCode}, msg={result.ErrorMessage}");

        return new FirmwareQueryResult
        {
            Status = status,
            ErrorMessage = result.ErrorMessage,
            RetryAfterSeconds = result.RetryAfterSeconds
        };
    }

    /// <summary>
    /// 在推荐列表中挑选单组件设备（面盘 / 踏板）的主固件：
    /// 优先 main_controller；接口返回未知组件且仅一条记录时回退使用该条。
    /// </summary>
    public static FirmwareVersionInfo? SelectSingleComponentFirmware(IReadOnlyList<FirmwareVersionInfo> firmwares)
    {
        var main = firmwares.FirstOrDefault(f => f.IsMainController);
        if (main != null) return main;
        return firmwares.Count == 1 ? firmwares[0] : null;
    }

    /// <summary>
    /// 把接口返回的文件地址解析为可下载的绝对地址：
    /// 绝对地址直接使用；/uploads/... 等相对地址相对于后端站点根地址拼接。
    /// </summary>
    public static string ResolveFileUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "";
        if (Uri.TryCreate(url, UriKind.Absolute, out _)) return url;
        return ApiEnvironment.MediaBaseUrl + (url.StartsWith('/') ? url : "/" + url);
    }

    /// <summary>
    /// 下载固件二进制文件并校验 SHA-256（流式读取，边下边算，5 分钟超时）。
    /// 校验值缺失或不一致时返回不可用结果，调用方不得进入刷写流程。
    /// </summary>
    /// <param name="fileUrl">接口返回的固件文件地址</param>
    /// <param name="expectedSha256">接口返回的文件原始字节 SHA-256（64 位十六进制）</param>
    /// <param name="progress">下载进度回调（0-100）</param>
    /// <param name="ct">取消令牌</param>
    public async Task<FirmwareDownloadResult> DownloadFirmwareAsync(
        string fileUrl,
        string? expectedSha256,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        var expected = expectedSha256?.Trim();
        if (string.IsNullOrEmpty(expected) || expected.Length != 64 || !expected.All(Uri.IsHexDigit))
        {
            Debug.WriteLine($"[FirmwareApi] 固件缺少有效 sha256，拒绝下载: {fileUrl}");
            return new FirmwareDownloadResult
            {
                HashMismatch = true,
                ErrorMessage = "固件缺少有效的 sha256 校验值"
            };
        }

        var fullUrl = ResolveFileUrl(fileUrl);
        Debug.WriteLine($"[FirmwareApi] 下载固件文件: {fullUrl}");

        try
        {
            using var httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };

            var response = await httpClient.GetAsync(fullUrl, HttpCompletionOption.ResponseHeadersRead, ct);

            if (!response.IsSuccessStatusCode)
            {
                Debug.WriteLine($"[FirmwareApi] 下载失败: HTTP {(int)response.StatusCode}");
                return new FirmwareDownloadResult { ErrorMessage = $"下载失败: HTTP {(int)response.StatusCode}" };
            }

            var totalBytes = response.Content.Headers.ContentLength ?? -1;
            using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var ms = new MemoryStream();
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var readBuffer = new byte[8192];
            int bytesRead;
            long totalRead = 0;

            while ((bytesRead = await stream.ReadAsync(readBuffer, ct)) > 0)
            {
                await ms.WriteAsync(readBuffer.AsMemory(0, bytesRead), ct);
                hasher.AppendData(readBuffer, 0, bytesRead);
                totalRead += bytesRead;

                if (totalBytes > 0 && progress != null)
                    progress.Report((int)(totalRead * 100 / totalBytes));
            }

            // 传输截断时按下载失败处理
            if (totalBytes > 0 && totalRead != totalBytes)
            {
                Debug.WriteLine($"[FirmwareApi] 固件下载不完整: 期望 {totalBytes} 字节，实际 {totalRead} 字节");
                return new FirmwareDownloadResult { ErrorMessage = "固件下载不完整" };
            }

            var actual = Convert.ToHexString(hasher.GetHashAndReset());
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                Debug.WriteLine($"[FirmwareApi] sha256 校验失败: 期望={expected}, 实际={actual}, 大小={totalRead} 字节");
                return new FirmwareDownloadResult
                {
                    HashMismatch = true,
                    ErrorMessage = "固件文件 sha256 校验不通过"
                };
            }

            var firmwareData = ms.ToArray();
            Debug.WriteLine($"[FirmwareApi] 固件下载并校验通过: {firmwareData.Length} 字节, sha256={actual}");
            return new FirmwareDownloadResult { Data = firmwareData };
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[FirmwareApi] 下载异常: {ex.Message}");
            return new FirmwareDownloadResult { ErrorMessage = ex.Message };
        }
    }

    /// <summary>释放 API 客户端资源</summary>
    public void Dispose()
    {
        _apiClient.Dispose();
    }
}
