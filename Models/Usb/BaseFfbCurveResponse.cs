namespace HITAPEX.Models.Usb;

/// <summary>设备上报的基座力反馈线性参数（协议 0x2111 Get 响应）</summary>
/// <remarks>
/// 固定 5 个曲线控制点，每个点由 X/Y 两个字节组成，取值范围 0-100。
/// </remarks>
public class BaseFfbCurveResponse
{
    /// <summary>5 个控制点的 X 坐标</summary>
    public byte[] Xs { get; set; } = new byte[5];

    /// <summary>5 个控制点的 Y 坐标</summary>
    public byte[] Ys { get; set; } = new byte[5];
}
