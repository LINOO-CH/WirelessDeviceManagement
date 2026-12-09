using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace WirelessDeviceManagement;

/// <summary>
/// Strict whitelist reader for ATK / VXE / VGN wireless mice built on the Compx / Nordic
/// 17-byte vendor HID protocol (Report ID 0x08, command 0x04, sum mod 256 == 0x55).
/// Unknown VID_3554 / VID_373B hardware is never opened for writing.
/// </summary>
internal static class CompxMouseReader
{
    private const string CompxVendorToken = "VID_3554";
    private const string AtkVendorToken = "VID_373B";
    private const ushort VendorUsagePage = 0xFF02;
    private const ushort VendorUsage = 0x0002;
    private const byte ReportId = 0x08;
    private const byte BatteryCommand = 0x04;
    private const byte ChecksumMagic = 0x55;
    private const int ReportLength = 17;
    private const int CommandTimeoutMs = 250;

    internal static readonly CompxDeviceSpec[] KnownDevices =
    [
        new("VID_3554&PID_F58E", "VXE R1 SE+", IsReceiver: true),
        new("VID_3554&PID_F58F", "VXE R1 SE+", IsReceiver: false),
        new("VID_373B&PID_1085", "VXE R1 SE+", IsReceiver: true),
    ];

    private static readonly ICompxTransport DefaultTransport = new NativeCompxTransport();

    internal static CompxDeviceSpec? FindCompatibleDevice(string deviceId, string? productName, IReadOnlyList<CompxDeviceSpec>? catalog = null)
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
        info.OutputLength == ReportLength &&
        info.InputLength == ReportLength &&
        info.HasOutputReportId(ReportId) &&
        info.HasInputReportId(ReportId);

    public static async Task<IReadOnlyList<UsbDeviceReading>> ReadAsync(string[] allHidPaths, CancellationToken token)
    {
        var devices = allHidPaths
            .Where(path => path.Contains(CompxVendorToken, StringComparison.OrdinalIgnoreCase) ||
                path.Contains(AtkVendorToken, StringComparison.OrdinalIgnoreCase))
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
        ICompxTransport transport,
        CancellationToken token,
        IReadOnlyList<CompxDeviceSpec>? catalog = null)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
            return null;

        if (FindCompatibleDevice(deviceId, productName, catalog) is not CompxDeviceSpec spec)
            return null;

        foreach (var path in paths)
        {
            token.ThrowIfCancellationRequested();
            if (!transport.TryGetCollectionInfo(path, out var info) || !IsCompatibleCollection(info))
                continue;

            using var session = transport.OpenSession(path);
            if (session is null)
                continue;

            try
            {
                var request = BuildBatteryRequest();
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(CommandTimeoutMs);

                await session.WriteAsync(request, timeout.Token).ConfigureAwait(false);
                var reply = new byte[ReportLength];
                while (await session.ReadAsync(reply, timeout.Token).ConfigureAwait(false) is int length && length >= ReportLength)
                {
                    if (ParseBatteryResponse(reply.AsSpan(0, length)) is CompxBatteryReading reading)
                    {
                        if (!reading.Online)
                            return null;

                        var displayName = !string.IsNullOrWhiteSpace(productName) ? productName : spec.DefaultName;
                        var connection = spec.IsReceiver ? "USB 接收器" : "USB";
                        return new UsbDeviceReading(deviceId, new Peripheral(displayName, connection, reading.Percent, PeripheralKind.Mouse, reading.Charging)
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

    internal static byte[] BuildBatteryRequest()
    {
        var report = new byte[ReportLength];
        report[0] = ReportId;
        report[1] = BatteryCommand;
        report[ReportLength - 1] = ComputeChecksum(report.AsSpan(0, ReportLength - 1));
        return report;
    }

    internal static byte ComputeChecksum(ReadOnlySpan<byte> payloadWithoutChecksum)
    {
        int sum = 0;
        for (int i = 0; i < payloadWithoutChecksum.Length; i++)
            sum += payloadWithoutChecksum[i];
        return (byte)((ChecksumMagic - (sum & 0xFF)) & 0xFF);
    }

    internal static bool VerifyChecksum(ReadOnlySpan<byte> report)
    {
        if (report.Length < ReportLength)
            return false;
        int sum = 0;
        for (int i = 0; i < ReportLength; i++)
            sum += report[i];
        return (sum & 0xFF) == ChecksumMagic;
    }

    internal static CompxBatteryReading? ParseBatteryResponse(ReadOnlySpan<byte> report)
    {
        if (report.Length < ReportLength || report[0] != ReportId || report[1] != BatteryCommand || !VerifyChecksum(report))
            return null;

        byte percent = report[6];
        byte connectFlag = report[7];
        int voltageMv = (report[8] << 8) | report[9];
        if (percent > 100)
            return null;

        // Sleeping/unconnected wireless mouse reports 0% and 0 mV.
        if (percent == 0 && voltageMv == 0)
            return new CompxBatteryReading(Online: false, Percent: null, Charging: false);

        return new CompxBatteryReading(Online: true, Percent: percent, Charging: connectFlag == 1);
    }

    internal interface ICompxTransport
    {
        bool TryGetCollectionInfo(string path, out HidTransport.HidCollectionInfo info);
        ICompxSession? OpenSession(string path);
    }

    internal interface ICompxSession : IDisposable
    {
        Task WriteAsync(byte[] report, CancellationToken token);
        Task<int> ReadAsync(byte[] buffer, CancellationToken token);
    }

    private sealed class NativeCompxTransport : ICompxTransport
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

        public ICompxSession? OpenSession(string path)
        {
            var handle = HidTransport.OpenHidHandle(path, readOnly: false, overlapped: true);
            if (handle.IsInvalid)
            {
                handle.Dispose();
                return null;
            }
            return new NativeCompxSession(handle);
        }
    }

    private sealed class NativeCompxSession : ICompxSession
    {
        private readonly SafeFileHandle handle;
        private readonly FileStream stream;

        public NativeCompxSession(SafeFileHandle handle)
        {
            this.handle = handle;
            stream = new FileStream(handle, FileAccess.ReadWrite, ReportLength, isAsync: true);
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

    internal readonly record struct CompxDeviceSpec(string Id, string DefaultName, bool IsReceiver, string? RequiredProduct = null);
    internal readonly record struct CompxBatteryReading(bool Online, int? Percent, bool Charging);
}
