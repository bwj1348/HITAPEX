using System.Diagnostics;
using HITAPEX.Models.Usb;

namespace HITAPEX.Services;

/// <summary>
/// 设备预设名刷新服务 —— 在应用启动、切换到设备页、设备热插拔时主动读取一次设备端预设名，
/// 读取结果写入 <see cref="DevicePresetStateService"/> 缓存，供标题栏弹窗直接展示。
/// </summary>
public static class DevicePresetNameRefreshService
{
    private static readonly DeviceType[] AllDeviceTypes =
    [
        DeviceType.Base,
        DeviceType.Wheel,
        DeviceType.Pedal,
        DeviceType.Shifter
    ];

    public static Task RefreshAllAsync()
        => Task.WhenAll(AllDeviceTypes.Select(RefreshAsync));

    public static async Task RefreshAsync(DeviceType deviceType)
    {
        var device = PresetApplyService.FindTargetDevice(deviceType);
        if (device == null || App.ProtocolService == null)
            return;

        DevicePresetStateService.MarkReading(deviceType, device.DeviceKey);

        try
        {
            await App.ProtocolService.GetPresetNameAsync(device.DeviceKey, deviceType, 1500);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[DevicePresetRefresh] 读取 {deviceType} 预设名失败: {ex.Message}");
            DevicePresetStateService.UpdateFromDevice(deviceType, device.DeviceKey, null);
        }
    }
}
