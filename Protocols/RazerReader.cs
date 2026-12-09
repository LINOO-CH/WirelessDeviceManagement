using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace WirelessDeviceManagement;

internal static class RazerReader
{
    private const string RazerVendorToken = "VID_1532";
    private const int WindowsFeatureReportLength = 91; // 1-byte Report ID (0x00) + 90-byte OpenRazer payload
    private const byte FeatureReportId = 0x00;
    private const ushort GenericDesktopUsagePage = 0x0001;
    private const ushort MouseUsage = 0x0002;
    private const ushort KeyboardUsage = 0x0006;
    private const ushort VendorUsagePageStart = 0xFF00;
    private const byte PowerCommandClass = 0x07;
    private const byte BatteryLevelCommandId = 0x80;
    private const byte ChargingStatusCommandId = 0x84;
    private const byte StatusSuccess = 0x02;
    private const byte StatusBusy = 0x01;
    private const byte StatusTimeout = 0x04;
    private const byte StatusNotSupported = 0x05;
    private const int DefaultPollDelayMs = 35;

    // Verified OpenRazer wireless mice & receivers with deterministic Transaction IDs.
    // Unknown VID_1532 models are never probed so wired/unsupported hardware cannot lock up.
    internal static readonly RazerDeviceSpec[] KnownDevices =
    [
        new("VID_1532&PID_007A", "Razer Viper Ultimate", PeripheralKind.Mouse, 0x1F, IsReceiver: false),
        new("VID_1532&PID_007B", "Razer Viper Ultimate", PeripheralKind.Mouse, 0x1F, IsReceiver: true),
        new("VID_1532&PID_0086", "Razer Basilisk Ultimate", PeripheralKind.Mouse, 0x1F, IsReceiver: false),
        new("VID_1532&PID_0088", "Razer Basilisk Ultimate", PeripheralKind.Mouse, 0x1F, IsReceiver: true),
        new("VID_1532&PID_008F", "Razer Naga Pro", PeripheralKind.Mouse, 0x1F, IsReceiver: false),
        new("VID_1532&PID_0090", "Razer Naga Pro", PeripheralKind.Mouse, 0x1F, IsReceiver: true),
        new("VID_1532&PID_00A5", "Razer Viper V2 Pro", PeripheralKind.Mouse, 0x1F, IsReceiver: false),
        new("VID_1532&PID_00A6", "Razer Viper V2 Pro", PeripheralKind.Mouse, 0x1F, IsReceiver: true),
        new("VID_1532&PID_00AA", "Razer Basilisk V3 Pro", PeripheralKind.Mouse, 0x1F, IsReceiver: false),
        new("VID_1532&PID_00AB", "Razer Basilisk V3 Pro", PeripheralKind.Mouse, 0x1F, IsReceiver: true),
        new("VID_1532&PID_00B3", "Razer HyperPolling Wireless Dongle", PeripheralKind.Mouse, 0x1F, IsReceiver: true),
        new("VID_1532&PID_00B6", "Razer DeathAdder V3 Pro", PeripheralKind.Mouse, 0x1F, IsReceiver: false),
        new("VID_1532&PID_00B7", "Razer DeathAdder V3 Pro", PeripheralKind.Mouse, 0x1F, IsReceiver: true),
        new("VID_1532&PID_00C0", "Razer Viper V3 Pro", PeripheralKind.Mouse, 0x1F, IsReceiver: false),
        new("VID_1532&PID_00C1", "Razer Viper V3 Pro", PeripheralKind.Mouse, 0x1F, IsReceiver: true),
    ];

    private static readonly ConcurrentDictionary<string, byte> UnsupportedCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly IRazerTransport DefaultTransport = new NativeRazerTransport();

    internal static RazerDeviceSpec? FindCompatibleDevice(string deviceId, string? productName, IReadOnlyList<RazerDeviceSpec>? catalog = null)
    {
        var specs = catalog ?? KnownDevices;
        foreach (var spec in specs)
        {
            if (!deviceId.StartsWith($@"USB\{spec.Id}\", StringComparison.OrdinalIgnoreCase))
                continue;
            if (spec.RequiredProduct is null || string.Equals(spec.RequiredProduct, productName, StringComparison.OrdinalIgnoreCase))
                return spec;
        }
        return null;
    }

    internal static bool IsCompatibleCollection(HidTransport.HidCollectionInfo info)
    {
        if (info.FeatureLength != WindowsFeatureReportLength || !info.HasFeatureReportId(FeatureReportId))
            return false;

        return info.UsagePage >= VendorUsagePageStart ||
            (info.UsagePage == GenericDesktopUsagePage && info.Usage is MouseUsage or KeyboardUsage);
    }

    public static async Task<IReadOnlyList<UsbDeviceReading>> ReadAsync(string[] allHidPaths, CancellationToken token)
    {
        var devices = allHidPaths
            .Where(path => path.Contains(RazerVendorToken, StringComparison.OrdinalIgnoreCase))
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
        PruneCache(activeIds);

        if (devices.Length == 0)
            return [];

        var results = await Task.WhenAll(devices.Select(device =>
        {
            var productName = WindowsDeviceApi.GetUsbProductName(device.Instance) ?? WindowsDeviceApi.GetDisplayName(device.Instance);
            return ReadDeviceAsync(device.Id, productName, device.Paths, DefaultTransport, token);
        })).ConfigureAwait(false);
        return results.OfType<UsbDeviceReading>().ToArray();
    }

    private static void PruneCache(HashSet<string> activeIds)
    {
        foreach (var key in UnsupportedCache.Keys)
            if (!activeIds.Contains(key))
                UnsupportedCache.TryRemove(key, out _);
    }

    internal static async Task<UsbDeviceReading?> ReadDeviceAsync(
        string? deviceId,
        string? productName,
        string[] paths,
        IRazerTransport transport,
        CancellationToken token,
        IReadOnlyList<RazerDeviceSpec>? catalog = null,
        ConcurrentDictionary<string, byte>? unsupportedCache = null,
        int pollDelayMs = DefaultPollDelayMs)
    {
        if (deviceId is null)
            return null;

        var cache = unsupportedCache ?? UnsupportedCache;
        if (cache.ContainsKey(deviceId))
            return null;

        var spec = FindCompatibleDevice(deviceId, productName, catalog);
        if (spec is null)
            return null;

        var displayName = !string.IsNullOrWhiteSpace(productName) ? productName : spec.DisplayName;
        foreach (var path in paths)
        {
            token.ThrowIfCancellationRequested();
            if (!transport.TryGetCollectionInfo(path, out var info) || !IsCompatibleCollection(info))
                continue;

            using var session = transport.OpenSession(path);
            if (session is null)
                continue;

            var batteryReply = await QueryCommandAsync(session, spec.TransactionId, BatteryLevelCommandId, pollDelayMs, token)
                .ConfigureAwait(false);
            if (batteryReply is null)
                continue;

            var status = batteryReply[1];
            if (status == StatusNotSupported)
            {
                cache[deviceId] = 1;
                return null;
            }

            if (status == StatusTimeout)
                return null;

            if (ParseBatteryReply(batteryReply, spec.TransactionId) is not int percent)
                continue;

            var chargingReply = await QueryCommandAsync(session, spec.TransactionId, ChargingStatusCommandId, pollDelayMs, token)
                .ConfigureAwait(false);
            bool charging = chargingReply is not null && ParseChargingReply(chargingReply, spec.TransactionId) == true;

            // Razer wireless receivers commonly report raw=0 when the paired peripheral is powered off.
            if (spec.IsReceiver && percent == 0 && !charging)
                return null;

            var peripheral = new Peripheral(displayName, spec.IsReceiver ? "USB 接收器" : "USB", percent, spec.Kind, charging)
            {
                Source = BatterySource.UsbHid,
            };
            return new UsbDeviceReading(deviceId, peripheral);
        }

        return null;
    }

    private static async Task<byte[]?> QueryCommandAsync(IRazerFeatureSession session, byte transactionId, byte commandId,
        int pollDelayMs, CancellationToken token)
    {
        var request = BuildCommandReport(transactionId, PowerCommandClass, commandId);
        if (!session.SetFeature(request))
            return null;

        var reply = new byte[WindowsFeatureReportLength];
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (pollDelayMs > 0)
                await Task.Delay(pollDelayMs, token).ConfigureAwait(false);
            Array.Clear(reply);
            if (!session.GetFeature(reply))
                return null;

            if (!IsValidReplyHeader(reply, transactionId, PowerCommandClass, commandId))
                continue;
            if (reply[1] == StatusBusy)
                continue;
            return reply;
        }
        return null;
    }

    internal static byte[] BuildCommandReport(byte transactionId, byte commandClass, byte commandId, byte dataSize = 0x02)
    {
        var report = new byte[WindowsFeatureReportLength];
        report[0] = FeatureReportId; // Windows Report ID
        report[1] = 0x00; // Status (request)
        report[2] = transactionId;
        report[3] = 0x00; // Remaining packets Hi
        report[4] = 0x00; // Remaining packets Lo
        report[5] = 0x00; // Protocol type
        report[6] = dataSize;
        report[7] = commandClass;
        report[8] = commandId;
        report[89] = ComputeChecksum(report);
        return report;
    }

    internal static byte ComputeChecksum(ReadOnlySpan<byte> windowsReport)
    {
        // OpenRazer XOR checksum covers payload bytes [2..87] (indices 3..88 in 91-byte Windows buffer).
        byte crc = 0;
        for (int i = 3; i <= 88 && i < windowsReport.Length; i++)
            crc ^= windowsReport[i];
        return crc;
    }

    internal static bool IsValidReplyHeader(ReadOnlySpan<byte> reply, byte expectedTransactionId, byte expectedClass, byte expectedCommand) =>
        reply.Length == WindowsFeatureReportLength &&
        reply[2] == expectedTransactionId &&
        reply[7] == expectedClass &&
        reply[8] == expectedCommand &&
        reply[89] == ComputeChecksum(reply);

    internal static int? ParseBatteryReply(ReadOnlySpan<byte> reply, byte expectedTransactionId)
    {
        if (!IsValidReplyHeader(reply, expectedTransactionId, PowerCommandClass, BatteryLevelCommandId) ||
            reply[1] != StatusSuccess)
            return null;

        byte raw = reply[10]; // payload[9]
        return (int)Math.Round(raw * 100.0 / 255.0);
    }

    internal static bool? ParseChargingReply(ReadOnlySpan<byte> reply, byte expectedTransactionId)
    {
        if (!IsValidReplyHeader(reply, expectedTransactionId, PowerCommandClass, ChargingStatusCommandId) ||
            reply[1] != StatusSuccess)
            return null;

        return reply[10] switch
        {
            0 => false,
            1 => true,
            _ => null,
        };
    }

    internal interface IRazerTransport
    {
        bool TryGetCollectionInfo(string path, out HidTransport.HidCollectionInfo info);
        IRazerFeatureSession? OpenSession(string path);
    }

    internal interface IRazerFeatureSession : IDisposable
    {
        bool SetFeature(byte[] buffer);
        bool GetFeature(byte[] buffer);
    }

    private sealed class NativeRazerTransport : IRazerTransport
    {
        public bool TryGetCollectionInfo(string path, out HidTransport.HidCollectionInfo info)
        {
            using var handle = HidTransport.OpenHidMetadataHandle(path);
            if (!handle.IsInvalid)
                return HidTransport.TryGetCollectionInfo(handle, out info);

            using var fallback = HidTransport.OpenHidHandle(path, readOnly: true, overlapped: false);
            if (!fallback.IsInvalid)
                return HidTransport.TryGetCollectionInfo(fallback, out info);

            info = default;
            return false;
        }

        public IRazerFeatureSession? OpenSession(string path)
        {
            var handle = HidTransport.OpenHidMetadataHandle(path);
            if (handle.IsInvalid)
            {
                handle.Dispose();
                handle = HidTransport.OpenHidHandle(path, readOnly: false, overlapped: false);
            }
            if (handle.IsInvalid)
            {
                handle.Dispose();
                return null;
            }
            return new NativeRazerFeatureSession(handle);
        }
    }

    private sealed class NativeRazerFeatureSession : IRazerFeatureSession
    {
        private readonly SafeFileHandle handle;

        public NativeRazerFeatureSession(SafeFileHandle handle) => this.handle = handle;

        public bool SetFeature(byte[] buffer) => HidTransport.SetFeature(handle, buffer);

        public bool GetFeature(byte[] buffer) => HidTransport.GetFeature(handle, buffer);

        public void Dispose() => handle.Dispose();
    }

    internal sealed record RazerDeviceSpec(
        string Id,
        string DisplayName,
        PeripheralKind Kind,
        byte TransactionId,
        bool IsReceiver,
        string? RequiredProduct = null);
}
