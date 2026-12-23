using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using HITAPEX.Models;
using HITAPEX.Services;

namespace HITAPEX.Services.Data.Api;

/// <summary>
/// 推荐版本查询结果的业务状态。
/// </summary>
public enum InstallerQueryStatus
{
    /// <summary>查询到唯一一条推荐版本</summary>
    Success,
    /// <summary>没有匹配的推荐版本（total=0），不等于"已是最新版本"</summary>
    NoRecommendation,
    /// <summary>匹配到多条推荐版本，属于后台配置异常</summary>
    RecommendationConflict,
    /// <summary>安装包对象缺失或缺少有效 sha256，不可安装</summary>
    InvalidInstaller,
    /// <summary>查询参数不合法（SYSTEM_VALIDATION_ERROR）</summary>
    InvalidQuery,
    /// <summary>认证或授权失败（SYSTEM_UNAUTHORIZED）</summary>
    Unauthorized,
    /// <summary>请求过于频繁（SYSTEM_RATE_LIMITED）</summary>
    RateLimited,
    /// <summary>服务端异常（SYSTEM_INTERNAL）</summary>
    ServerError,
    /// <summary>网络不可达、超时等无响应场景</summary>
    NetworkError
}

/// <summary>
/// 推荐版本查询结果。查询失败与"没有推荐"必须分开处理，不能都当作已是最新版本。
/// </summary>
public class InstallerQueryResult
{
    /// <summary>业务状态</summary>
    public InstallerQueryStatus Status { get; init; }
    /// <summary>推荐版本记录（仅 Status=Success 时非空）</summary>
    public ClientInstallerInfo? Installer { get; init; }
    /// <summary>失败描述，用于日志</summary>
    public string? ErrorMessage { get; init; }
    /// <summary>限流倒计时秒数</summary>
    public int? RetryAfterSeconds { get; init; }

    /// <summary>查询是否成功</summary>
    public bool IsSuccess => Status == InstallerQueryStatus.Success;
}

/// <summary>
/// 安装包下载结果。哈希校验不通过时安装包不可用。
/// </summary>
public class InstallerDownloadResult
{
    /// <summary>下载完成的本地临时文件路径（校验通过后才非空）</summary>
    public string? FilePath { get; init; }
    /// <summary>是否下载并校验成功</summary>
    public bool IsSuccess => !string.IsNullOrEmpty(FilePath);
    /// <summary>sha256 校验不通过，或后端未提供有效校验值</summary>
    public bool HashMismatch { get; init; }
    /// <summary>失败描述，用于日志</summary>
    public string? ErrorMessage { get; init; }
}

/// <summary>
/// 客户端安装包 API 服务 —— 查询推荐版本、下载并校验安装包。
/// </summary>
/// <remarks>
/// 接口参考：docs/客户端安装包API文档.md（v1.0）。
/// 推荐版本通过 filters[is_recommended][$eq]=true 筛选，保持默认分页并以 meta.pagination.total 判断数量；
/// 下载后必须用 installer.sha256 校验原始字节，校验不通过或缺少校验值都不得安装。
/// </remarks>
public class ClientInstallerApiService
{
    private readonly ApiClient _apiClient;

    /// <summary>初始化客户端安装包 API 服务</summary>
    public ClientInstallerApiService()
    {
        _apiClient = new ApiClient(ApiEnvironment.ApiBaseUrl, ApiEnvironment.ApiToken);
    }

    /// <summary>
    /// 查询当前语言的推荐版本（按 is_recommended 过滤，保持默认分页）。
    /// </summary>
    /// <param name="ct">取消令牌</param>
    public async Task<InstallerQueryResult> GetRecommendedInstallerAsync(CancellationToken ct = default)
    {
        var locale = LocalizationService.Instance.CurrentLanguage == "en-US" ? "en" : "zh-Hans";
        var endpoint =
            $"/api/client-installers?filters[is_recommended][$eq]=true&populate[installer]=true&locale={locale}";

        Debug.WriteLine($"[ClientInstallerApi] 查询推荐版本 (locale={locale})...");

        var result = await _apiClient.GetAsync<ClientInstallerApiResponse>(endpoint, ct);

        if (!result.IsSuccess)
        {
            var status = result.ErrorCode switch
            {
                "SYSTEM_VALIDATION_ERROR" => InstallerQueryStatus.InvalidQuery,
                "SYSTEM_UNAUTHORIZED" => InstallerQueryStatus.Unauthorized,
                "SYSTEM_RATE_LIMITED" => InstallerQueryStatus.RateLimited,
                "SYSTEM_INTERNAL" => InstallerQueryStatus.ServerError,
                _ => result.StatusCode switch
                {
                    400 => InstallerQueryStatus.InvalidQuery,
                    401 or 403 => InstallerQueryStatus.Unauthorized,
                    429 => InstallerQueryStatus.RateLimited,
                    500 => InstallerQueryStatus.ServerError,
                    null => InstallerQueryStatus.NetworkError,
                    _ => InstallerQueryStatus.ServerError
                }
            };

            Debug.WriteLine($"[ClientInstallerApi] 查询失败: status={status}, code={result.ErrorCode}, msg={result.ErrorMessage}");
            return new InstallerQueryResult
            {
                Status = status,
                ErrorMessage = result.ErrorMessage,
                RetryAfterSeconds = result.RetryAfterSeconds
            };
        }

        var data = result.Data;
        var total = data?.Meta?.Pagination?.Total ?? data?.Data?.Count ?? 0;
        Debug.WriteLine($"[ClientInstallerApi] 推荐版本记录数: {total}");

        if (total == 0)
        {
            return new InstallerQueryResult { Status = InstallerQueryStatus.NoRecommendation };
        }

        if (total > 1)
        {
            // 多条推荐属于后台配置异常，不能随意取第一条
            Debug.WriteLine("[ClientInstallerApi] 检测到多条推荐版本，停止本次更新");
            return new InstallerQueryResult
            {
                Status = InstallerQueryStatus.RecommendationConflict,
                ErrorMessage = $"推荐版本配置异常: 匹配到 {total} 条"
            };
        }

        var installer = data!.Data[0];

        if (installer.Installer == null)
        {
            Debug.WriteLine("[ClientInstallerApi] 推荐版本缺少安装包对象");
            return new InstallerQueryResult
            {
                Status = InstallerQueryStatus.InvalidInstaller,
                ErrorMessage = "推荐版本缺少安装包文件"
            };
        }

        if (!InstallerFileInfo.HasValidSha256(installer.Installer))
        {
            Debug.WriteLine("[ClientInstallerApi] 安装包缺少有效 sha256，不可安装");
            return new InstallerQueryResult
            {
                Status = InstallerQueryStatus.InvalidInstaller,
                ErrorMessage = "安装包缺少有效的 sha256 校验值"
            };
        }

        Debug.WriteLine($"[ClientInstallerApi] 推荐版本: v{installer.Version}, 安装包: {installer.Installer.Name}");
        return new InstallerQueryResult
        {
            Status = InstallerQueryStatus.Success,
            Installer = installer
        };
    }

    /// <summary>
    /// 下载安装包到本地临时目录，并在下载过程中校验 SHA-256。
    /// 校验不通过或缺少校验值时，删除临时文件并返回失败结果。
    /// </summary>
    /// <param name="fileUrl">接口返回的安装包地址（绝对或 /uploads/... 相对地址）</param>
    /// <param name="expectedSha256">接口返回的 SHA-256（64 位十六进制）</param>
    /// <param name="progress">下载进度回调（0-100）</param>
    /// <param name="ct">取消令牌</param>
    public async Task<InstallerDownloadResult> DownloadInstallerAsync(
        string fileUrl,
        string? expectedSha256,
        IProgress<int>? progress = null,
        CancellationToken ct = default)
    {
        var expected = expectedSha256?.Trim();
        if (string.IsNullOrEmpty(expected) || expected.Length != 64 || !expected.All(Uri.IsHexDigit))
        {
            Debug.WriteLine($"[ClientInstallerApi] 安装包缺少有效 sha256，拒绝下载: {fileUrl}");
            return new InstallerDownloadResult
            {
                HashMismatch = true,
                ErrorMessage = "安装包缺少有效的 sha256 校验值"
            };
        }

        var fullUrl = ResolveFileUrl(fileUrl);
        Debug.WriteLine($"[ClientInstallerApi] 下载安装包: {fullUrl}");

        try
        {
            using var httpClient = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
            httpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", ApiEnvironment.ApiToken);

            var response = await httpClient.GetAsync(fullUrl, HttpCompletionOption.ResponseHeadersRead, ct);

            if (!response.IsSuccessStatusCode)
            {
                Debug.WriteLine($"[ClientInstallerApi] 下载失败: HTTP {(int)response.StatusCode}");
                return new InstallerDownloadResult { ErrorMessage = $"下载失败: HTTP {(int)response.StatusCode}" };
            }

            var totalBytes = response.Content.Headers.ContentLength ?? -1;
            var fileName = Path.GetFileName(new Uri(fullUrl).AbsolutePath);
            var tempPath = Path.Combine(Path.GetTempPath(), fileName);

            using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None);
            using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

            var readBuffer = new byte[8192];
            int bytesRead;
            long totalRead = 0;

            while ((bytesRead = await stream.ReadAsync(readBuffer, ct)) > 0)
            {
                await fs.WriteAsync(readBuffer.AsMemory(0, bytesRead), ct);
                hasher.AppendData(readBuffer, 0, bytesRead);
                totalRead += bytesRead;

                if (totalBytes > 0 && progress != null)
                {
                    progress.Report((int)(totalRead * 100 / totalBytes));
                }
            }

            // 传输截断：删除残留文件，避免被安装器误用
            if (totalBytes > 0 && totalRead != totalBytes)
            {
                Debug.WriteLine($"[ClientInstallerApi] 安装包下载不完整: 期望 {totalBytes} 字节，实际 {totalRead} 字节");
                TryDelete(tempPath);
                return new InstallerDownloadResult { ErrorMessage = "安装包下载不完整" };
            }

            var actual = Convert.ToHexString(hasher.GetHashAndReset());
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                Debug.WriteLine($"[ClientInstallerApi] sha256 校验失败: 期望={expected}, 实际={actual}, 大小={totalRead} 字节");
                TryDelete(tempPath);
                return new InstallerDownloadResult
                {
                    HashMismatch = true,
                    ErrorMessage = "安装包 sha256 校验不通过"
                };
            }

            Debug.WriteLine($"[ClientInstallerApi] 安装包下载并校验通过: {tempPath} ({totalRead} 字节)");
            return new InstallerDownloadResult { FilePath = tempPath };
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ClientInstallerApi] 下载异常: {ex.Message}");
            return new InstallerDownloadResult { ErrorMessage = ex.Message };
        }
    }

    /// <summary>
    /// 把接口返回的文件地址解析为绝对地址：
    /// 完整地址直接使用；/uploads/... 相对于后端站点根地址拼接，不能拼 /api。
    /// </summary>
    public static string ResolveFileUrl(string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return "";
        if (Uri.TryCreate(url, UriKind.Absolute, out _)) return url;
        return ApiEnvironment.MediaBaseUrl + (url.StartsWith('/') ? url : "/" + url);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[ClientInstallerApi] 删除临时文件失败: {ex.Message}");
        }
    }

    /// <summary>释放 API 客户端资源</summary>
    public void Dispose()
    {
        _apiClient.Dispose();
    }
}
