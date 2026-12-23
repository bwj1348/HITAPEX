using HITAPEX.Properties;

namespace HITAPEX.Services.Data.Api;

/// <summary>
/// API 环境配置的单一入口（P0-9 第一步）：
/// 后端地址与 Strapi API Token 只在这里定义，避免在各业务服务中重复硬编码。
/// 优先级：环境变量 &gt; 用户设置（ApiBaseUrl）&gt; 内置默认值。
/// </summary>
/// <remarks>
/// 当前 Token 仍以内置常量形式保留，本次只完成“单点维护”；
/// 后续步骤会把它迁移到外部配置，并由服务端轮换（见审查报告 P0-9）。
/// </remarks>
public static class ApiEnvironment
{
    /// <summary>内置默认站点根地址（不含 /api）</summary>
    private const string DefaultBaseUrl = "http://192.168.1.214:1337";

    /// <summary>内置默认 Strapi API Token（临时保留，后续迁移到外部配置）</summary>
    private const string DefaultApiToken = "b04e4b2ffa76e8ca6fc718886f85ba14bc4f06fc2dc706c34f3b3d2a1ffa7e41d178fbb7d232c2a27249f0de3b4f005558a00dba5a7ecda453fb280f7019578f3790b1c872b7160efb6fdf985524c74aa217a56f31f81ad18cec31ceee82c3fee19cf51300229104d3842e300ab899646e229b5a9c3b6852effc7e80e2d4421d";

    /// <summary>站点根地址（不含 /api），可由环境变量 HITAPEX_API_BASE_URL 覆盖</summary>
    public static string BaseUrl { get; } = ResolveBaseUrl();

    /// <summary>API 基础地址（含 /api）</summary>
    public static string ApiBaseUrl => BaseUrl + "/api";

    /// <summary>媒体资源根地址（与站点根一致，不能拼接 /api）</summary>
    public static string MediaBaseUrl => BaseUrl;

    /// <summary>Strapi API Token，可由环境变量 HITAPEX_API_TOKEN 覆盖</summary>
    public static string ApiToken { get; } = ResolveToken();

    private static string ResolveBaseUrl()
    {
        var env = Environment.GetEnvironmentVariable("HITAPEX_API_BASE_URL");
        if (!string.IsNullOrWhiteSpace(env))
            return env.TrimEnd('/');

        var setting = Settings.Default.ApiBaseUrl;
        if (!string.IsNullOrWhiteSpace(setting))
            return setting.TrimEnd('/');

        return DefaultBaseUrl;
    }

    private static string ResolveToken()
    {
        var env = Environment.GetEnvironmentVariable("HITAPEX_API_TOKEN");
        if (!string.IsNullOrWhiteSpace(env))
            return env.Trim();

        return DefaultApiToken;
    }
}
