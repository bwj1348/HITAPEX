using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.Json;
using HITAPEX.Models;
using HITAPEX.Services;
using Xunit;
using static HITAPEX.Services.TelemetryAPI;

public class TelemetryTests
{
    [Fact]
    public void NativeSdkAndLayoutMatch()
    {
        Assert.Throws<InvalidOperationException>(() => ValidateLayout(10200));
        ValidateLayout(GetSDKVersion());
        Assert.Equal(271, Marshal.OffsetOf<NormalizedData>(nameof(NormalizedData.steeringWheelTorqueST)).ToInt32());
        Assert.Equal(341, Marshal.OffsetOf<NormalizedData>("isOvertakeAvailable").ToInt32());
        Assert.Equal(344, Marshal.OffsetOf<NormalizedData>("_reserved").ToInt32());
        Assert.Equal(464, Marshal.OffsetOf<NormalizedData>("_sdkTail").ToInt32());
        Assert.Equal(4, Marshal.OffsetOf<TelemetryUDPSettings>("forwardCount").ToInt32());
        var data = CreateNormalizedData();
        var status = new TelemetryStatus();
        try
        {
            Assert.False(StartTelemetry(0));
            Assert.Equal((int)TelemetryErrorCode.InvalidGameId, GetLastTelemetryError());
            Assert.NotEmpty(GetLastErrorMessage());
            Assert.True(StartTelemetry((int)GameId.AssettoCorsa));
            Assert.Equal(0, GetLastTelemetryError());
            Assert.True(GetTelemetryData(ref data));
            Assert.True(GetTelemetryStatus(ref status));
            Assert.Equal((int)TelemetrySdkState.Running, status.sdkState);
            Assert.Equal(0UL, data.validFlagsHigh);
            Assert.Equal(4, data.isWheelLocked.Length);
            Assert.Equal(6, data.steeringWheelTorqueST.Length);
            Assert.All(data.steeringWheelTorqueST, sample => Assert.Equal(0f, sample));
        }
        finally { StopTelemetry(); }
        Assert.False(GetTelemetryData(ref data));
        Assert.True(GetTelemetryStatus(ref status));
        Assert.Equal((int)TelemetryConnState.Idle, status.connState);
    }

    [Fact]
    public void GameCatalogMatchesAllFormatsAndLocales()
    {
        var games = GameListConfig.GetGames();
        Assert.Equal(34, games.Count);
        Assert.Equal(Enum.GetValues<GameId>().Select(id => (int)id).Where(id => id != 0).Order(),
            games.Select(game => game.Id).Order());
        Assert.Equal(28, TelemetryParameter.All.Count);
        Assert.Equal(28, TelemetryParameter.All.Select(p => p.LocKey).Distinct().Count());
        var names = TelemetrySupportService.Load((int)GameId.AssettoCorsa)!.Keys.Order().ToArray();
        Assert.Equal(71, names.Length);
        Assert.All(TelemetryParameter.All.SelectMany(p => p.CsvNames), name => Assert.Contains(name, names));
        foreach (var game in games)
        {
            Assert.True(GameProcessRegistry.TryGet(game.Id, out _));
            Assert.Equal(game.NeedUdpPortConfig, TelemetryUdpSettingsService.GetDefaultListenPort(game.Id) != 0);
            var table = TelemetrySupportService.Load(game.Id);
            Assert.NotNull(table);
            Assert.Equal(names, table.Keys.Order());
            Assert.True(table["当前转速"]);
        }
        Assert.Null(TelemetrySupportService.Load(0));
        var f125 = TelemetrySupportService.Load(3059520)!;
        var f126 = TelemetrySupportService.Load(3059520, true)!;
        Assert.Equal(names, f126.Keys.Order());
        Assert.Equal(3, names.Count(name => f125[name] != f126[name]));
        Assert.All(TelemetryParameter.All, p => Assert.Equal(p.IsSupported(f125), p.IsSupported(f126)));
        Assert.True(f126["直道模式是否触发"]);
        Assert.False(f125["直道模式是否触发"]);
        var wf = TelemetrySupportService.Load(1203190)!;
        Assert.True(wf["车轮抱死"] && wf["车轮打滑"]);
        Assert.False(wf["轮胎核心温度"] || wf["绿旗"]);
        foreach (string lang in new[] { "en-US", "zh-CN" })
        {
            using var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Locales", lang + ".json")));
            foreach (var p in TelemetryParameter.All)
                Assert.False(string.IsNullOrEmpty(json.RootElement.GetProperty(p.LocKey).GetString()));
        }
    }

    [Fact]
    public void CombinedRowsUseTheSupportedSubfields()
    {
        var wf = TelemetrySupportService.Load(1203190);
        var rf2 = TelemetrySupportService.Load(365960);
        TelemetryParameter Row(string key) => TelemetryParameter.All.Single(p => p.LocKey == "Telemetry." + key);
        Assert.False(Row("Flags").IsSupported(wf));
        Assert.False(Row("TireTemperature").IsSupported(wf));
        Assert.True(Row("WheelSlipping").IsSupported(wf));
        Assert.True(Row("Drs").IsSupported(rf2));
        Assert.All(TelemetryParameter.All, p => Assert.False(p.IsSupported(null)));
    }

    [Theory]
    [InlineData("Flags", "虚拟安全车")]
    [InlineData("TireTemperature", "胎面外侧温度")]
    [InlineData("Ers", "ERS回收级别")]
    [InlineData("FuelLevel", "剩余油量百分比")]
    public void SingleFieldEnablesOnlyItsOwnRow(string key, string field)
    {
        var table = new Dictionary<string, bool> { [field] = true };
        Assert.Equal("Telemetry." + key, Assert.Single(TelemetryParameter.All.Where(p => p.IsSupported(table))).LocKey);
    }

    [Fact]
    public void PerFrameBitsAndGearLabelFollowTheSdk()
    {
        var data = CreateNormalizedData();
        data.validFlagsHigh = 1UL | 1UL << 63;
        Assert.True(SupportsBit(data, 64) && SupportsBit(data, 127));
        Assert.False(SupportsBit(data, 0) || SupportsBit(data, 63));
        Assert.Throws<ArgumentOutOfRangeException>(() => SupportsBit(data, 128));
        Assert.Throws<ArgumentOutOfRangeException>(() => SupportsBit(data, -1));
        data.validFlags = ValidFlags.StraightModeActive | ValidFlags.Gear | ValidFlags.GearLabel;
        data.gear = -2;
        data.gearLabel = "4H";
        Assert.Equal("4H", GetGearName(data));
        Assert.True(SupportsBit(data, 61));
        data.validFlags = ValidFlags.Gear;
        data.isStraightModeActive = true;
        Assert.Equal("R2", GetGearName(data));
        Assert.False(SupportsBit(data, 61));
    }

    [Fact]
    public void UnsupportedFieldsCannotLeakIntoUsbPackets()
    {
        var data = CreateNormalizedData();
        data.maxRpm = 9500;
        data.tyreCoreTemp[1] = 90;
        data.isGreenFlag = data.isYellowFlag = data.isStraightModeActive = true;
        data.validFlags = ValidFlags.StraightModeActive;
        var packets = TelemetryPacketBuilder.BuildAllPackets(data, 123);
        Assert.Equal(3, packets.Length);
        Assert.All(packets, p =>
        {
            Assert.Equal(64, p.Length);
            Assert.All(p.Skip(7), b => Assert.Equal(0, b));
        });
        data.validFlags |= ValidFlags.Rpm | ValidFlags.RaceFlag;
        data.rpm = 7200;
        var tracker = new TelemetryRpmTracker(GameId.LFS);
        tracker.Apply(ref data);
        var packet = TelemetryPacketBuilder.BuildVehicleInfo1Packet(data, 123);
        Assert.Equal(7200, BitConverter.ToUInt16(packet, 11));
        Assert.Equal(3, BitConverter.ToUInt16(packet, 52));
        Assert.Equal(0, packet[46]);
    }

    [Fact]
    public void OnlyWrcPatchGamesAllowUnknownAge()
    {
        var status = new TelemetryStatus { sdkState = 1, connState = 5, dataAgeMs = uint.MaxValue };
        Assert.True(CanUseFrame(GameId.WRC8, status));
        Assert.False(CanUseFrame(GameId.WRCGenerations, status));
        status.connState = 2;
        Assert.False(CanUseFrame(GameId.WRC8, status));
        status.dataAgeMs = status.staleTimeoutMs = 5000;
        Assert.True(CanUseFrame(GameId.IRacing, status));
        status.dataAgeMs++;
        Assert.False(CanUseFrame(GameId.IRacing, status));
        status.connState = 1;
        status.dataAgeMs = 0;
        Assert.False(CanUseFrame(GameId.WRC10, status));
    }

    [Fact]
    public void OnlyFixedPortsSupportOverridesAndTargetsMustBeValid()
    {
        Assert.Equal(7576, TelemetryUdpSettingsService.GetDefaultListenPort(299970));
        Assert.Equal(23123, TelemetryUdpSettingsService.GetDefaultListenPort(1203190));
        Assert.Equal(0, TelemetryUdpSettingsService.GetDefaultListenPort(2077750));
        var settings = new TelemetryUdpSettingsService.GameUdpSettings { ListenPort = 12345 };
        var target = new TelemetryUdpSettingsService.ForwardTargetSettings { Enabled = true, Ip = "::1", Port = 4000 };
        settings.ForwardTargets.Add(target);
        Assert.False(TelemetryUdpSettingsService.TryBuildSettings(settings, out _));
        target.Ip = "127.0.0.1";
        Assert.True(TelemetryUdpSettingsService.TryBuildSettings(settings, out var native));
        Assert.Equal(1u, native.forwardCount);
        Assert.Equal(8, native.forwardTargets.Length);
        Assert.Equal(12345, native.listenPort);
        for (int i = 0; i < 8; i++) settings.ForwardTargets.Add(target);
        Assert.False(TelemetryUdpSettingsService.TryBuildSettings(settings, out _));
    }

    [Fact]
    public void ConfigButtonMatchesListenerWithoutReplacingUnrelatedSettings()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "Player Name\r\nOutGauge Port 30000\r\n");
            TelemetryConfigService.ConfigureOutGauge(path, 31000);
            Assert.Equal("Player Name", File.ReadLines(path).First());
            Assert.Contains("OutGauge Port 31000", File.ReadAllLines(path));

            File.WriteAllText(path, "<root><motion><udp enabled='false' format='2026'/></motion></root>");
            Assert.True(TelemetryConfigService.ConfigureMotion(path, 23000, false));
            var udp = System.Xml.Linq.XDocument.Load(path).Descendants("udp").Single();
            Assert.Equal("2026", (string?)udp.Attribute("format"));
            Assert.Equal("23000", (string?)udp.Attribute("port"));
            Assert.Equal("true", (string?)udp.Attribute("enabled"));

            File.WriteAllText(path, "<root><motion_platform><custom_udp port='2000'/></motion_platform></root>");
            Assert.True(TelemetryConfigService.ConfigureMotion(path, 23001, true));
            var xml = System.Xml.Linq.XDocument.Load(path);
            Assert.Equal("2000", (string?)xml.Descendants("custom_udp").Single().Attribute("port"));
            Assert.Equal("23001", (string?)xml.Descendants("udp").Single().Attribute("port"));

            File.WriteAllText(path, """{"udp":{"packets":[{"structure":"custom1","port":3333}]}}""");
            Assert.True(TelemetryConfigService.ConfigureEaWrcPackets(path, 31500));
            Assert.True(TelemetryConfigService.ConfigureEaWrcPackets(path, 31501));
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            var packets = json.RootElement.GetProperty("udp").GetProperty("packets");
            Assert.Equal(6, packets.GetArrayLength());
            Assert.Equal(3333, packets[0].GetProperty("port").GetInt32());
            Assert.All(packets.EnumerateArray().Skip(1), p => Assert.Equal(31501, p.GetProperty("port").GetInt32()));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(GameId.PMR)]
    [InlineData(GameId.Wreckfest2)]
    public void NativeUdpSupportsOverrideAndClear(GameId game)
    {
        var settings = new TelemetryUdpSettingsService.GameUdpSettings { ListenPort = 31500 };
        Assert.True(TelemetryUdpSettingsService.TryBuildSettings(settings, out var native));
        Assert.True(SetUDPSettings((int)game, ref native));
        Assert.True(SetUDPSettings((int)game, IntPtr.Zero));
    }

    [Fact]
    public void OutGaugeLoopbackReachesNormalizedFrameAndUsbPacket()
    {
        // 仅使用本机临时端口，不读取或改写用户保存的 UDP 设置。
        using var sender = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        IPEndPoint endpoint;
        using (var probe = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            endpoint = (IPEndPoint)probe.Client.LocalEndPoint!;

        const int game = (int)GameId.LFS;
        var settings = new TelemetryUdpSettingsService.GameUdpSettings { ListenPort = (ushort)endpoint.Port };
        Assert.True(TelemetryUdpSettingsService.TryBuildSettings(settings, out var native));
        Assert.True(SetUDPSettings(game, ref native));
        try
        {
            Assert.True(StartTelemetry(game));
            // https://en.lfsmanual.net/wiki/OutGauge （无可选 ID 的 92 字节帧）
            byte[] payload = new byte[92];
            "XFG"u8.CopyTo(payload.AsSpan(4));
            payload[10] = 4;
            BitConverter.TryWriteBytes(payload.AsSpan(12), 25f);
            BitConverter.TryWriteBytes(payload.AsSpan(16), 4250f);
            var frame = CreateNormalizedData();
            var status = new TelemetryStatus();
            Assert.True(SpinWait.SpinUntil(() =>
            {
                BitConverter.TryWriteBytes(payload.AsSpan(), Environment.TickCount);
                sender.Send(payload, payload.Length, endpoint);
                Thread.Sleep(15);
                return GetTelemetryData(ref frame) && GetTelemetryStatus(ref status) &&
                       CanUseFrame(GameId.LFS, status) && HasFlag(frame, ValidFlags.Rpm) && frame.rpm == 4250;
            }, 2000));
            var packet = TelemetryPacketBuilder.BuildVehicleInfo1Packet(frame, 42);
            Assert.Equal(90f, BitConverter.ToSingle(packet, 7), 2);
            Assert.Equal(4250, BitConverter.ToUInt16(packet, 13));
        }
        finally
        {
            StopTelemetry();
            SetUDPSettings(game, IntPtr.Zero);
        }
    }
}
