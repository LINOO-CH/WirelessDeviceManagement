using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace WirelessDeviceManagement;

/// <summary>
/// Strict whitelist reader for HyperX wireless headsets using the documented 0x21 0xBB 0x0B
/// vendor HID battery command (e.g. HyperX Cloud Alpha Wireless, VID_03F0&amp;PID_098D).
/// Unlisted HP/HyperX PIDs are never opened for writing.
/// </summary>
internal static class HyperXHeadsetReader
{
    private const string HpVendorToken = "VID_03F0";
    private const ushort VendorUsagePage = 0xFF43;
    private const ushort VendorUsage = 0x0202;
    private const byte ReportId = 0x21;
    private const byte MagicHeader = 0xBB;
    private const byte BatteryCommand = 0x0B;
    private const int MinOutputReportLength = 31;
    private const int MinInputReportLength = 20;
    private const int CommandTimeoutMs = 250;

    internal static readonly HyperXDeviceSpec[] KnownDevices =
    [
        new("VID_03F0&PID_098D", "HyperX Cloud Alpha Wireless"),
    ];

    private static readonly IHyperXTransport DefaultTransport = new NativeHyperXTransport();

    internal static HyperXDeviceSpec? FindCompatibleDevice(string deviceId, string? productName, IReadOnlyList<HyperXDeviceSpec>? catalog = null)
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

    internal static bool IsCompatibleCollection(HidTransport.HidCollectionInfo info) =>
        info.UsagePage == VendorUsagePage &&
        info.Usage == VendorUsage &&
        info.OutputLength >= MinOutputReportLength &&
        info.InputLength >= MinInputReportLength &&
        info.HasOutputReportId(ReportId);

    public static async Task<IReadOnlyList<UsbDeviceReading>> ReadAsync(string[] allHidPaths, CancellationToken token)
    {
        var devices = allHidPaths
            .Where(path => path.Contains(HpVendorToken, StringComparison.OrdinalIgnoreCase))
            .Select(path => (Path: path, Device: WindowsDeviceApi.FindUsbDeviceForInterface(path)))
            .Where(entry => entry.Device.HasValue)
            .GroupBy(entry => entry.Device!.Value)
            .Select(group => (
                Instance: group.Key,
                Id: WindowsDeviceApi.GetInstanceId(group.Key),
                Paths: group.Select(entry => entry.Path).ToArray()))
            .ToArray();

        if (devices.Length == 0)
            return [];

        var results = await Task.WhenAll(devices.Select(device =>
        {
            var productName = WindowsDeviceApi.GetUsbProductName(device.Instance) ?? WindowsDeviceApi.GetDisplayName(device.Instance);
            return ReadDeviceAsync(device.Id, productName, device.Paths, DefaultTransport, token);
        })).ConfigureAwait(false);

        return results.OfType<UsbDeviceReading>().ToArray();
    }

    internal static async Task<UsbDeviceReading?> ReadDeviceAsync(
        string? deviceId,
        string? productName,
        string[] paths,
        IHyperXTransport transport,
        CancellationToken token,
        IReadOnlyList<HyperXDeviceSpec>? catalog = null)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
            return null;

        if (FindCompatibleDevice(deviceId, productName, catalog) is not HyperXDeviceSpec spec)
            return null;

        foreach (var path in paths)
        {
            token.ThrowIfCancellationRequested();
            if (!transport.TryGetCollectionInfo(path, out var info) || !IsCompatibleCollection(info))
                continue;

            using var session = transport.OpenSession(path, info.InputLength);
            if (session is null)
                continue;

            try
            {
                var request = BuildBatteryRequest(info.OutputLength);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(CommandTimeoutMs);

                await session.WriteAsync(request, timeout.Token).ConfigureAwait(false);
                var reply = new byte[info.InputLength];
                while (await session.ReadAsync(reply, timeout.Token).ConfigureAwait(false) is int length && length >= 4)
                {
                    if (ParseBatteryResponse(reply.AsSpan(0, length)) is HyperXBatteryReading reading)
                    {
                        if (!reading.Online)
                        {
                            return new UsbDeviceReading(deviceId, new Peripheral($"{spec.DefaultName} 接收器", "USB 接收器", null, PeripheralKind.Headphones)
                            {
                                ReceiverStatus = ReceiverLink.Offline,
                                StatusDetail = "接收器已插入，耳机当前处于离线或休眠状态。",
                            });
                        }

                        var displayName = !string.IsNullOrWhiteSpace(productName) ? productName : spec.DefaultName;
                        return new UsbDeviceReading(deviceId, new Peripheral(displayName, "USB 接收器", reading.Percent, PeripheralKind.Headphones)
                        {
                            Source = BatterySource.UsbHid,
                        });
                    }
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        return null;
    }

    internal static byte[] BuildBatteryRequest(int outputLength)
    {
        var report = new byte[Math.Max(MinOutputReportLength, outputLength)];
        report[0] = ReportId;
        report[1] = MagicHeader;
        report[2] = BatteryCommand;
        return report;
    }

    internal static HyperXBatteryReading? ParseBatteryResponse(ReadOnlySpan<byte> report)
    {
        if (report.Length < 4 || report[0] != ReportId || report[1] != MagicHeader || report[2] != BatteryCommand)
            return null;

        byte percent = report[3];
        if (percent > 100)
            return null;
        if (percent == 0)
            return new HyperXBatteryReading(Online: false, Percent: null);

        return new HyperXBatteryReading(Online: true, Percent: percent);
    }

    internal interface IHyperXTransport
    {
        bool TryGetCollectionInfo(string path, out HidTransport.HidCollectionInfo info);
        IHyperXSession? OpenSession(string path, int inputLength);
    }

    internal interface IHyperXSession : IDisposable
    {
        Task WriteAsync(byte[] report, CancellationToken token);
        Task<int> ReadAsync(byte[] buffer, CancellationToken token);
    }

    private sealed class NativeHyperXTransport : IHyperXTransport
    {
        public bool TryGetCollectionInfo(string path, out HidTransport.HidCollectionInfo info)
        {
            using var handle = HidTransport.OpenHidMetadataHandle(path);
            if (handle.IsInvalid)
            {
                info = default;
                return false;
            }
            return HidTransport.TryGetCollectionInfo(handle, out info);
        }

        public IHyperXSession? OpenSession(string path, int inputLength)
        {
            var handle = HidTransport.OpenHidHandle(path, readOnly: false, overlapped: true);
            if (handle.IsInvalid)
            {
                handle.Dispose();
                return null;
            }
            return new NativeHyperXSession(handle, inputLength);
        }
    }

    private sealed class NativeHyperXSession : IHyperXSession
    {
        private readonly SafeFileHandle handle;
        private readonly FileStream stream;

        public NativeHyperXSession(SafeFileHandle handle, int inputLength)
        {
            this.handle = handle;
            stream = new FileStream(handle, FileAccess.ReadWrite, Math.Max(MinInputReportLength, inputLength), isAsync: true);
        }

        public Task WriteAsync(byte[] report, CancellationToken token) =>
            stream.WriteAsync(report, token).AsTask();

        public Task<int> ReadAsync(byte[] buffer, CancellationToken token) =>
            stream.ReadAsync(buffer, token).AsTask();

        public void Dispose()
        {
            stream.Dispose();
            handle.Dispose();
        }
    }

    internal readonly record struct HyperXDeviceSpec(string Id, string DefaultName, string? RequiredProduct = null);
    internal readonly record struct HyperXBatteryReading(bool Online, int? Percent);
}
