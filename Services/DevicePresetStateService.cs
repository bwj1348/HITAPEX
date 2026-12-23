using HITAPEX.Models.Usb;

namespace HITAPEX.Services;

/// <summary>某一类设备当前预设状态（供标题栏弹窗直接读取）。</summary>
public sealed record DevicePresetState(
    DeviceType DeviceType,
    string? DeviceKey,
    string? PresetName,
    bool Connected,
    bool IsReading,
    DateTime UpdatedAt);

/// <summary>
/// 设备当前预设缓存 —— 只保存设备端已读取/已下发的预设名，不在弹窗打开时发起协议读取。
/// 数据来源：设备连接、设备页读取、热插拔读取、预设下发成功。
/// </summary>
public static class DevicePresetStateService
{
    private static readonly object Sync = new();
    private static readonly Dictionary<DeviceType, DevicePresetState> States = new();

    /// <summary>某一类设备状态变化；可能在后台线程触发。</summary>
    public static event Action<DeviceType>? Changed;

    public static void MarkConnected(DeviceType deviceType, string? deviceKey)
    {
        bool changed;
        lock (Sync)
        {
            States.TryGetValue(deviceType, out var existing);
            var sameDevice = existing?.DeviceKey != null &&
                             string.Equals(existing.DeviceKey, deviceKey, StringComparison.OrdinalIgnoreCase);
            var presetName = sameDevice ? existing!.PresetName : null;

            changed = SetStateLocked(new DevicePresetState(
                deviceType,
                deviceKey,
                presetName,
                Connected: true,
                IsReading: string.IsNullOrWhiteSpace(presetName),
                DateTime.Now));
        }

        if (changed)
            Changed?.Invoke(deviceType);
    }

    public static void MarkDisconnected(DeviceType deviceType, string? deviceKey)
    {
        bool changed;
        lock (Sync)
        {
            if (!States.TryGetValue(deviceType, out var existing))
                return;

            if (!string.IsNullOrWhiteSpace(deviceKey) &&
                !string.IsNullOrWhiteSpace(existing.DeviceKey) &&
                !string.Equals(existing.DeviceKey, deviceKey, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            changed = SetStateLocked(existing with
            {
                DeviceKey = null,
                PresetName = null,
                Connected = false,
                IsReading = false,
                UpdatedAt = DateTime.Now
            });
        }

        if (changed)
            Changed?.Invoke(deviceType);
    }

    public static void MarkReading(DeviceType deviceType, string? deviceKey)
    {
        bool changed;
        lock (Sync)
        {
            States.TryGetValue(deviceType, out var existing);
            if (existing != null &&
                !string.IsNullOrWhiteSpace(deviceKey) &&
                !string.IsNullOrWhiteSpace(existing.DeviceKey) &&
                !string.Equals(existing.DeviceKey, deviceKey, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            changed = SetStateLocked(new DevicePresetState(
                deviceType,
                deviceKey ?? existing?.DeviceKey,
                existing?.PresetName,
                Connected: true,
                IsReading: true,
                DateTime.Now));
        }

        if (changed)
            Changed?.Invoke(deviceType);
    }

    /// <summary>设备端读取完成或预设下发成功时更新缓存。</summary>
    public static void UpdateFromDevice(DeviceType deviceType, string? deviceKey, string? presetName)
    {
        var normalized = string.IsNullOrWhiteSpace(presetName) ? null : presetName.Trim();

        bool changed;
        lock (Sync)
        {
            States.TryGetValue(deviceType, out var existing);

            // 旧设备的迟到响应不要覆盖新设备状态
            if (existing != null &&
                !string.IsNullOrWhiteSpace(deviceKey) &&
                !string.IsNullOrWhiteSpace(existing.DeviceKey) &&
                !string.Equals(existing.DeviceKey, deviceKey, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            // 读取超时/空名称时保留上一次有效名称，避免弹窗突然变空
            if (normalized == null && existing?.PresetName != null)
            {
                changed = SetStateLocked(existing with
                {
                    Connected = true,
                    IsReading = false,
                    UpdatedAt = DateTime.Now
                });
            }
            else
            {
                changed = SetStateLocked(new DevicePresetState(
                    deviceType,
                    deviceKey ?? existing?.DeviceKey,
                    normalized,
                    Connected: true,
                    IsReading: false,
                    DateTime.Now));
            }
        }

        if (changed)
            Changed?.Invoke(deviceType);
    }

    public static DevicePresetState? Get(DeviceType deviceType)
    {
        lock (Sync)
        {
            return States.TryGetValue(deviceType, out var state) ? state : null;
        }
    }

    /// <summary>调用方需持有 Sync。</summary>
    private static bool SetStateLocked(DevicePresetState state)
    {
        if (States.TryGetValue(state.DeviceType, out var existing) && existing == state)
            return false;

        States[state.DeviceType] = state;
        return true;
    }
}
