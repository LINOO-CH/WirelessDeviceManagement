using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace WirelessDeviceManagement;

internal static class LogitechHidppReader
{
    private const string LogitechVendorToken = "VID_046D";
    private const byte ShortReportId = 0x10;
    private const byte LongReportId = 0x11;
    private const int LongReportLength = 20;
    private const ushort VendorUsagePage = 0xFF00;
    private const ushort LongReportUsage = 0x0002;
    private const byte DefaultSoftwareId = 0x0A;
    private const byte DirectDeviceIndex = 0xFF;
    private const byte PingMarker = 0xAA;
    private static int softwareIdCounter;
    private const byte Hidpp20ErrorFeature = 0xFF;
    private const byte Hidpp10ErrorSubId = 0x8F;
    private const ushort FeatureDeviceName = 0x0005;
    private const ushort FeatureBatteryStatus = 0x1000;
    private const ushort FeatureBatteryVoltage = 0x1001;
    private const ushort FeatureUnifiedBattery = 0x1004;
    private const int CommandTimeoutMs = 200;

    // Verified Logitech HID++ 2.0 receivers (Linux hid-logitech-dj / Solaar) and
    // direct USB wireless-capable mice (Linux hid-logitech-hidpp). Unknown VID_046D
    // models are never written to and continue falling back to Windows/BLE battery APIs.
    internal static readonly DeviceSpec[] KnownDevices =
    [
        new("VID_046D&PID_C548", "Logi Bolt", 6, IsReceiver: true),
        new("VID_046D&PID_C52B", "Logitech Unifying", 6, IsReceiver: true),
        new("VID_046D&PID_C532", "Logitech Unifying", 6, IsReceiver: true),
        new("VID_046D&PID_C539", "Logitech Lightspeed", 2, IsReceiver: true),
        new("VID_046D&PID_C53F", "Logitech Lightspeed", 2, IsReceiver: true),
        new("VID_046D&PID_C541", "Logitech Lightspeed", 2, IsReceiver: true),
        new("VID_046D&PID_C545", "Logitech Lightspeed", 2, IsReceiver: true),
        new("VID_046D&PID_C547", "Logitech Lightspeed", 2, IsReceiver: true),
        new("VID_046D&PID_C54D", "Logitech Lightspeed", 2, IsReceiver: true),
        new("VID_046D&PID_C088", "Logitech G Pro Wireless", 1, IsReceiver: false),
        new("VID_046D&PID_C08D", "Logitech G502 Lightspeed", 1, IsReceiver: false),
        new("VID_046D&PID_C094", "Logitech G Pro X Superlight", 1, IsReceiver: false),
    ];

    private static readonly (int Millivolts, int Percent)[] LiPoVoltageCurve =
    [
        (4186, 100),
        (4067, 90),
        (3989, 80),
        (3922, 70),
        (3859, 60),
        (3811, 50),
        (3778, 40),
        (3751, 30),
        (3717, 20),
        (3671, 10),
        (3500, 0),
    ];

    private static readonly ConcurrentDictionary<string, CachedSlot> SlotCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, byte> UnsupportedCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ILogitechTransport DefaultTransport = new NativeLogitechTransport();

    internal static bool IsKnownReceiver(string deviceId) =>
        KnownDevices.Any(device => device.IsReceiver && MatchesUsbId(deviceId, device.Id));

    internal static DeviceSpec? FindKnownReceiver(string deviceId) =>
        KnownDevices.FirstOrDefault(device => device.IsReceiver && MatchesUsbId(deviceId, device.Id));

    internal static DeviceSpec? FindCompatibleDevice(string deviceId, string? productName, IReadOnlyList<DeviceSpec>? catalog = null)
    {
        var specs = catalog ?? KnownDevices;
        foreach (var spec in specs)
        {
            if (!MatchesUsbId(deviceId, spec.Id))
                continue;
            if (spec.RequiredProduct is null || string.Equals(spec.RequiredProduct, productName, StringComparison.OrdinalIgnoreCase))
                return spec;
        }
        return null;
    }

    internal static bool IsCompatibleCollection(HidTransport.HidCollectionInfo info) =>
        info.UsagePage == VendorUsagePage &&
        info.Usage == LongReportUsage &&
        info.InputLength == LongReportLength &&
        info.OutputLength == LongReportLength &&
        info.HasInputReportId(LongReportId) &&
        info.HasOutputReportId(LongReportId);

    public static async Task<IReadOnlyList<UsbDeviceReading>> ReadAsync(string[] allHidPaths, CancellationToken token)
    {
        var devices = allHidPaths
            .Where(path => path.Contains(LogitechVendorToken, StringComparison.OrdinalIgnoreCase))
            .Select(path => (Path: path, Device: WindowsDeviceApi.FindUsbDeviceForInterface(path)))
            .Where(entry => entry.Device.HasValue)
            .GroupBy(entry => entry.Device!.Value)
            .Select(group => (
                Instance: group.Key,
                Id: WindowsDeviceApi.GetInstanceId(group.Key),
                Paths: group.Select(entry => entry.Path).ToArray()))
            .ToArray();

        var activeIds = devices.Select(device => device.Id).OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        PruneCaches(activeIds);

        if (devices.Length == 0)
            return [];

        var results = await Task.WhenAll(devices.Select(device =>
        {
            var productName = WindowsDeviceApi.GetUsbProductName(device.Instance) ?? WindowsDeviceApi.GetDisplayName(device.Instance);
            return ReadDeviceAsync(device.Id, productName, device.Paths, DefaultTransport, token);
        })).ConfigureAwait(false);
        return results.SelectMany(list => list).ToArray();
    }

    private static void PruneCaches(HashSet<string> activeDeviceIds)
    {
        foreach (var key in SlotCache.Keys)
        {
            int separator = key.LastIndexOf('#');
            var deviceId = separator > 0 ? key[..separator] : key;
            if (!activeDeviceIds.Contains(deviceId))
                SlotCache.TryRemove(key, out _);
        }

        foreach (var key in UnsupportedCache.Keys)
        {
            int separator = key.LastIndexOf('#');
            var deviceId = separator > 0 ? key[..separator] : key;
            if (!activeDeviceIds.Contains(deviceId))
                UnsupportedCache.TryRemove(key, out _);
        }
    }

    internal static async Task<IReadOnlyList<UsbDeviceReading>> ReadDeviceAsync(
        string? deviceId,
        string? productName,
        string[] paths,
        ILogitechTransport transport,
        CancellationToken token,
        IReadOnlyList<DeviceSpec>? catalog = null,
        ConcurrentDictionary<string, CachedSlot>? slotCache = null,
        ConcurrentDictionary<string, byte>? unsupportedCache = null)
    {
        if (deviceId is null)
            return [];

        var spec = FindCompatibleDevice(deviceId, productName, catalog);
        if (spec is null)
            return [];

        var cache = slotCache ?? SlotCache;
        var unsupported = unsupportedCache ?? UnsupportedCache;
        foreach (var path in paths)
        {
            token.ThrowIfCancellationRequested();
            if (!transport.TryGetCollectionInfo(path, out var info) || !IsCompatibleCollection(info))
                continue;

            using var session = transport.OpenSession(path);
            if (session is null)
                continue;

            var readings = new List<UsbDeviceReading>();
            try
            {
                if (spec.IsReceiver)
                {
                    for (byte slot = 1; slot <= spec.MaxSlots; slot++)
                    {
                        token.ThrowIfCancellationRequested();
                        var peripheral = await ReadIndexAsync(session, deviceId, spec, slot, isDirect: false, productName, cache, unsupported, token)
                            .ConfigureAwait(false);
                        if (peripheral is not null)
                            readings.Add(new UsbDeviceReading(deviceId, peripheral));
                    }
                }
                else
                {
                    var direct = await ReadIndexAsync(session, deviceId, spec, DirectDeviceIndex, isDirect: true, productName, cache, unsupported, token)
                        .ConfigureAwait(false);
                    if (direct is not null)
                        readings.Add(new UsbDeviceReading(deviceId, direct));
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return readings;
        }

        return [];
    }

    private static async Task<Peripheral?> ReadIndexAsync(ILogitechSession session, string deviceId, DeviceSpec spec,
        byte index, bool isDirect, string? usbProductName, ConcurrentDictionary<string, CachedSlot> cache,
        ConcurrentDictionary<string, byte> unsupported, CancellationToken token)
    {
        var connection = isDirect ? "USB" : spec.ConnectionLabel;
        var cacheKey = $"{deviceId}#{index}";
        // A receiver slot can be paired to a different device while the USB instance stays connected.
        if (isDirect && unsupported.ContainsKey(cacheKey))
            return null;

        if (isDirect && cache.TryGetValue(cacheKey, out var cached))
        {
            var reading = await QueryBatteryAsync(session, index, cached.BatteryKind, cached.BatteryFeatureIndex, token)
                .ConfigureAwait(false);
            if (reading.HasValue)
                return ToPeripheral(cached.Name, connection, cached.Kind, reading.Value);

            cache.TryRemove(cacheKey, out _);
        }

        if (!await PingHidpp20Async(session, index, token).ConfigureAwait(false))
            return null;

        var unified = await QueryFeatureIndexAsync(session, index, FeatureUnifiedBattery, token).ConfigureAwait(false);
        var status = unified.Index is null
            ? await QueryFeatureIndexAsync(session, index, FeatureBatteryStatus, token).ConfigureAwait(false)
            : default;
        var voltage = unified.Index is null && status.Index is null
            ? await QueryFeatureIndexAsync(session, index, FeatureBatteryVoltage, token).ConfigureAwait(false)
            : default;

        var (batteryKind, batteryIndex) = unified.Index is byte u ? (BatteryFeatureKind.UnifiedBattery, u)
            : status.Index is byte s ? (BatteryFeatureKind.BatteryStatus, s)
            : voltage.Index is byte v ? (BatteryFeatureKind.BatteryVoltage, v)
            : (BatteryFeatureKind.None, (byte)0);

        if (batteryKind == BatteryFeatureKind.None)
        {
            if (isDirect && unified.ExplicitUnsupported && status.ExplicitUnsupported && voltage.ExplicitUnsupported)
                unsupported[cacheKey] = 1;
            return null;
        }

        var batteryReading = await QueryBatteryAsync(session, index, batteryKind, batteryIndex, token).ConfigureAwait(false);
        if (!batteryReading.HasValue)
            return null;

        var fallbackName = isDirect
            ? !string.IsNullOrWhiteSpace(usbProductName) ? usbProductName : spec.DisplayName
            : $"{spec.DisplayName} 设备 #{index}";
        var (name, kind) = await QueryDeviceIdentityAsync(session, index, fallbackName, token).ConfigureAwait(false);
        if (isDirect)
            cache[cacheKey] = new CachedSlot(name, kind, batteryKind, batteryIndex);
        return ToPeripheral(name, connection, kind, batteryReading.Value);
    }

    private static Peripheral ToPeripheral(string name, string connection, PeripheralKind kind, HidppBatteryReading reading) =>
        new(name, connection, reading.Percent, kind, reading.Charging)
        {
            HasBatteryLevelOnly = reading.LevelOnly,
            Source = BatterySource.UsbHid,
        };

    private static async Task<bool> PingHidpp20Async(ILogitechSession session, byte deviceIndex, CancellationToken token)
    {
        byte swId = NextSoftwareId(ref softwareIdCounter);
        var reply = await SendCommandAsync(session, deviceIndex, 0x00, 0x01, [0x00, 0x00, PingMarker], token, swId)
            .ConfigureAwait(false);
        return reply is not null && IsValidPingReply(reply, deviceIndex, PingMarker, swId);
    }

    internal static byte NextSoftwareId(ref int counter) =>
        (byte)((uint)(Interlocked.Increment(ref counter) - 1) % 15 + 1);

    internal static bool IsValidPingReply(ReadOnlySpan<byte> reply, byte deviceIndex, byte pingMarker, byte softwareId = DefaultSoftwareId) =>
        reply.Length >= 7 &&
        reply[0] is ShortReportId or LongReportId &&
        reply[1] == deviceIndex &&
        reply[2] == 0x00 &&
        reply[3] == ((0x01 << 4) | softwareId) &&
        reply[4] >= 2 &&
        reply[6] == pingMarker;

    private static async Task<FeatureQueryResult> QueryFeatureIndexAsync(ILogitechSession session, byte deviceIndex, ushort featureId, CancellationToken token)
    {
        byte[] parameters = [(byte)(featureId >> 8), (byte)(featureId & 0xFF), 0];
        var reply = await SendCommandAsync(session, deviceIndex, 0x00, 0x00, parameters, token).ConfigureAwait(false);
        if (reply is null || reply.Length < 5)
            return default;
        return reply[4] != 0
            ? new FeatureQueryResult(reply[4], ExplicitUnsupported: false)
            : new FeatureQueryResult(null, ExplicitUnsupported: true);
    }

    private static async Task<HidppBatteryReading?> QueryBatteryAsync(ILogitechSession session, byte deviceIndex,
        BatteryFeatureKind kind, byte featureIndex, CancellationToken token)
    {
        byte functionId = kind == BatteryFeatureKind.UnifiedBattery ? (byte)1 : (byte)0;
        var reply = await SendCommandAsync(session, deviceIndex, featureIndex, functionId, [], token).ConfigureAwait(false);
        if (reply is null || reply.Length < 7)
            return null;

        var payload = reply.AsSpan(4);
        return kind switch
        {
            BatteryFeatureKind.UnifiedBattery => ParseUnifiedBattery(payload),
            BatteryFeatureKind.BatteryStatus => ParseBatteryStatus(payload),
            BatteryFeatureKind.BatteryVoltage => ParseBatteryVoltage(payload),
            _ => null,
        };
    }

    private static async Task<(string Name, PeripheralKind Kind)> QueryDeviceIdentityAsync(ILogitechSession session, byte deviceIndex,
        string fallbackName, CancellationToken token)
    {
        string name = fallbackName;
        var kind = PeripheralDiscovery.IdentifyKind(name);
        if ((await QueryFeatureIndexAsync(session, deviceIndex, FeatureDeviceName, token).ConfigureAwait(false)).Index is not byte nameFeature)
            return (name, kind);

        var countReply = await SendCommandAsync(session, deviceIndex, nameFeature, 0x00, [], token).ConfigureAwait(false);
        if (countReply is not null && countReply.Length >= 5 && countReply[4] is > 0 and <= 64)
        {
            int expectedLength = countReply[4];
            var bytes = new List<byte>(expectedLength);
            for (int offset = 0; offset < expectedLength; offset += 16)
            {
                var chunkReply = await SendCommandAsync(session, deviceIndex, nameFeature, 0x01, [(byte)offset], token).ConfigureAwait(false);
                if (chunkReply is null || chunkReply.Length < 5)
                    break;
                int take = Math.Min(expectedLength - offset, chunkReply.Length - 4);
                for (int i = 0; i < take; i++)
                    bytes.Add(chunkReply[4 + i]);
            }
            var parsedName = Encoding.UTF8.GetString(bytes.ToArray()).TrimEnd('\0').Trim();
            if (parsedName.Length > 0)
                name = parsedName;
        }

        var typeReply = await SendCommandAsync(session, deviceIndex, nameFeature, 0x02, [], token).ConfigureAwait(false);
        kind = typeReply is not null && typeReply.Length >= 5
            ? MapDeviceType(typeReply[4], name)
            : PeripheralDiscovery.IdentifyKind(name);
        return (name, kind);
    }

    private static async Task<byte[]?> SendCommandAsync(ILogitechSession session, byte deviceIndex, byte featureIndex,
        byte functionId, byte[] parameters, CancellationToken token, byte? explicitSoftwareId = null)
    {
        byte swId = explicitSoftwareId ?? NextSoftwareId(ref softwareIdCounter);
        var request = new byte[LongReportLength];
        request[0] = LongReportId;
        request[1] = deviceIndex;
        request[2] = featureIndex;
        byte functionAndSw = (byte)((functionId << 4) | swId);
        request[3] = functionAndSw;
        parameters.AsSpan(0, Math.Min(parameters.Length, LongReportLength - 4)).CopyTo(request.AsSpan(4));

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(CommandTimeoutMs);
        try
        {
            await session.WriteAsync(request, timeout.Token).ConfigureAwait(false);
            var reply = new byte[LongReportLength];
            while (await session.ReadAsync(reply, timeout.Token).ConfigureAwait(false) is int length && length >= 7)
            {
                if (reply[0] is not (ShortReportId or LongReportId) || reply[1] != deviceIndex)
                    continue;
                if (IsErrorFrame(reply.AsSpan(0, length), deviceIndex, featureIndex, functionAndSw))
                    return null;
                if (reply[2] == featureIndex && reply[3] == functionAndSw)
                    return reply[..length];
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        return null;
    }

    internal static bool IsErrorFrame(ReadOnlySpan<byte> reply, byte deviceIndex, byte featureIndex, byte functionAndSw)
    {
        if (reply.Length < 6 || reply[1] != deviceIndex)
            return false;
        if (reply[2] == Hidpp20ErrorFeature && reply[3] == featureIndex && reply[4] == functionAndSw)
            return true;
        return reply[2] == Hidpp10ErrorSubId;
    }

    internal static HidppBatteryReading? ParseUnifiedBattery(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 3)
            return null;

        byte percentage = payload[0];
        byte level = payload[1];
        byte status = payload[2];
        if (status > 7)
            return null;

        bool charging = status is 1 or 2 or 4;
        if (percentage is >= 1 and <= 100)
            return new HidppBatteryReading(percentage, charging, LevelOnly: false);

        int? bucket = (level & 0x08) != 0 ? 100
            : (level & 0x04) != 0 ? 70
            : (level & 0x02) != 0 ? 40
            : (level & 0x01) != 0 ? 10
            : null;
        return bucket.HasValue || charging
            ? new HidppBatteryReading(bucket, charging, LevelOnly: bucket.HasValue)
            : null;
    }

    internal static HidppBatteryReading? ParseBatteryStatus(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 3)
            return null;

        byte percentage = payload[0];
        byte status = payload[2];
        if (status > 7 || percentage > 100)
            return null;

        bool charging = status is 1 or 2 or 4;
        int? percent = percentage > 0 ? percentage : null;
        return percent.HasValue || charging
            ? new HidppBatteryReading(percent, charging, LevelOnly: false)
            : null;
    }

    internal static HidppBatteryReading? ParseBatteryVoltage(ReadOnlySpan<byte> payload)
    {
        if (payload.Length < 3)
            return null;

        int voltageMv = (payload[0] << 8) | payload[1];
        if (voltageMv is < 2800 or > 4500)
            return null;

        byte flags = payload[2];
        bool externalPower = (flags & 0x80) != 0;
        int chargeState = flags & 0x07;
        bool charging = externalPower && chargeState == 0;
        int percent = EstimateLiPoPercent(voltageMv);
        return new HidppBatteryReading(percent, charging, LevelOnly: false);
    }

    internal static int EstimateLiPoPercent(int voltageMv)
    {
        if (voltageMv >= LiPoVoltageCurve[0].Millivolts)
            return 100;
        if (voltageMv <= LiPoVoltageCurve[^1].Millivolts)
            return 0;

        for (int i = 0; i < LiPoVoltageCurve.Length - 1; i++)
        {
            var (highMv, highPct) = LiPoVoltageCurve[i];
            var (lowMv, lowPct) = LiPoVoltageCurve[i + 1];
            if (voltageMv >= lowMv)
            {
                double ratio = (double)(voltageMv - lowMv) / (highMv - lowMv);
                return (int)Math.Round(lowPct + ratio * (highPct - lowPct));
            }
        }

        return 0;
    }

    internal static PeripheralKind MapDeviceType(byte deviceType, string name) => deviceType switch
    {
        0 or 2 => PeripheralKind.Keyboard,
        3 or 4 or 5 => PeripheralKind.Mouse,
        8 => PeripheralKind.Headphones,
        _ => PeripheralDiscovery.IdentifyKind(name),
    };

    private static bool MatchesUsbId(string deviceId, string id) =>
        deviceId.StartsWith($@"USB\{id}\", StringComparison.OrdinalIgnoreCase);

    internal interface ILogitechTransport
    {
        bool TryGetCollectionInfo(string path, out HidTransport.HidCollectionInfo info);
        ILogitechSession? OpenSession(string path);
    }

    internal interface ILogitechSession : IDisposable
    {
        Task WriteAsync(byte[] report, CancellationToken token);
        Task<int> ReadAsync(byte[] buffer, CancellationToken token);
    }

    private sealed class NativeLogitechTransport : ILogitechTransport
    {
        public bool TryGetCollectionInfo(string path, out HidTransport.HidCollectionInfo info)
        {
            using var handle = HidTransport.OpenHidMetadataHandle(path);
            if (!handle.IsInvalid)
                return HidTransport.TryGetCollectionInfo(handle, out info);

            using var fallback = HidTransport.OpenHidHandle(path, readOnly: true, overlapped: true);
            if (!fallback.IsInvalid)
                return HidTransport.TryGetCollectionInfo(fallback, out info);

            info = default;
            return false;
        }

        public ILogitechSession? OpenSession(string path)
        {
            var handle = HidTransport.OpenHidHandle(path, readOnly: false, overlapped: true);
            if (handle.IsInvalid)
            {
                handle.Dispose();
                return null;
            }
            return new NativeLogitechSession(handle);
        }
    }

    private sealed class NativeLogitechSession : ILogitechSession
    {
        private readonly SafeFileHandle handle;
        private readonly FileStream stream;

        public NativeLogitechSession(SafeFileHandle handle)
        {
            this.handle = handle;
            stream = new FileStream(handle, FileAccess.ReadWrite, 1, isAsync: true);
        }

        public Task WriteAsync(byte[] report, CancellationToken token) => stream.WriteAsync(report, token).AsTask();

        public Task<int> ReadAsync(byte[] buffer, CancellationToken token) => stream.ReadAsync(buffer, token).AsTask();

        public void Dispose()
        {
            stream.Dispose();
            handle.Dispose();
        }
    }

    internal enum BatteryFeatureKind { None, UnifiedBattery, BatteryStatus, BatteryVoltage }

    internal sealed record CachedSlot(string Name, PeripheralKind Kind, BatteryFeatureKind BatteryKind, byte BatteryFeatureIndex);

    internal sealed record DeviceSpec(string Id, string DisplayName, byte MaxSlots, bool IsReceiver, string? RequiredProduct = null)
    {
        public string ConnectionLabel => IsReceiver ? $"{DisplayName} 接收器" : "USB";
    }

    internal readonly record struct HidppBatteryReading(int? Percent, bool Charging, bool LevelOnly);

    private readonly record struct FeatureQueryResult(byte? Index, bool ExplicitUnsupported);
}
