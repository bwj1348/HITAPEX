namespace Installer.Core;

/// <summary>
/// 路径校验结果。IsValid 为 true 时 ErrorKey 为 null，NormalizedPath 为规范化后的绝对路径；
/// 否则 ErrorKey 为本地化资源键（Setup.*），ErrorArg 为格式化参数。
/// </summary>
public sealed record PathValidationResult(
    bool IsValid,
    string? ErrorKey = null,
    string ErrorArg = "",
    string? NormalizedPath = null);