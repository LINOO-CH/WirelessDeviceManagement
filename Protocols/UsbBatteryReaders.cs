using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace WirelessDeviceManagement;

internal static class UsbBatteryReaders
{
    private static readonly TimeSpan PassiveCacheLifetime = TimeSpan.FromSeconds(60);
    private static readonly ConcurrentDictionary<string, int> FirmwareCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, (BatteryReading Reading, DateTimeOffset SeenAt)> PassiveReadingCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, HidTransport.PassiveHidListener> PassiveListeners = new(StringComparer.OrdinalIgnoreCase);

    internal static event Action? ReadingUpdated;

    static UsbBatteryReaders()
    {
        SonyControllerReader.ReadingUpdated += () => ReadingUpdated?.Invoke();
    }

    private static readonly UsbProfile[] Profiles =
    [
        new("VID_2023&PID_F013", "MCHOSE A5 系列鼠标", PeripheralKind.Mouse, 0xFFFF, null, true, ReadA5Async),
        new("VID_2023&PID_F019", "MCHOSE A5 Pro Max", PeripheralKind.Mouse, 0xFFFF, null, false, ReadA5Async),
        new("VID_291D&PID_385D", "MCHOSE V9 PRO", PeripheralKind.Headphones, 0xFF90, 1, true, ReadV9Async,
            Product: "MCHOSE V9 PRO", MinimumFirmware: 8),
        new("VID_291D&PID_385D", "MCHOSE G9 PRO", PeripheralKind.Headphones, 0xFF90, 1, true, ReadV9Async,
            Product: "MCHOSE G9 PRO", MinimumFirmware: 6),
        new("VID_291D&PID_385D", "MCHOSE V9", PeripheralKind.Headphones, 0, null, true, null, Product: "MCHOSE V9"),
        new("VID_291D&PID_385D", "MCHOSE G9", PeripheralKind.Headphones, 0, null, true, null, Product: "MCHOSE G9"),
        new("VID_291D&PID_385D", "MCHOSE S9 PRO", PeripheralKind.Headphones, 0, null, true, null, Product: "MCHOSE S9 PRO"),
        new("VID_3837&PID_600A", "MCHOSE V9 Turbo+", PeripheralKind.Headphones, 0xFF90, 1, true, ReadV9Async),
        new("VID_36B0&PID_3071", "WOBKEY Rainy75 V2", PeripheralKind.Keyboard, 0xFF60, 0x61, true, ReadRainyAsync,
            ReadOnly: true, PassiveInputLength: 257, PassiveParser: ParseRainyBattery),
        new("VID_36B0&PID_3075", "WOBKEY Rainy75 V2", PeripheralKind.Keyboard, 0xFF60, 0x61, false, ReadRainyAsync,
            ReadOnly: true, PassiveInputLength: 257, PassiveParser: ParseRainyBattery),
    ];

    internal static bool HasDedicatedReader(string deviceId, string? productName = null) =>
        FindProfile(deviceId, productName) is not null ||
        LogitechHidppReader.IsKnownReceiver(deviceId) ||
        CompxMouseReader.FindCompatibleDevice(deviceId, productName) is not null ||
        HyperXHeadsetReader.FindCompatibleDevice(deviceId, productName) is not null;

    internal static bool IsDedicatedReceiver(string deviceId, string? productName) =>
        FindProfile(deviceId, productName) is { IsReceiver: true } ||
        LogitechHidppReader.IsKnownReceiver(deviceId) ||
        RazerReader.FindCompatibleDevice(deviceId, productName) is { IsReceiver: true } ||
        CompxMouseReader.FindCompatibleDevice(deviceId, productName) is { IsReceiver: true } ||
        HyperXHeadsetReader.FindCompatibleDevice(deviceId, productName) is not null;

    internal static void StopBackgroundListeners()
    {
        foreach (var key in PassiveListeners.Keys)
        {
            if (PassiveListeners.TryRemove(key, out var listener))
                listener.Dispose();
        }
        PassiveReadingCache.Clear();
        SonyControllerReader.StopBackgroundListeners();
    }

    public static async Task<IReadOnlyList<UsbDeviceReading>> ReadAsync(CancellationToken cancellationToken)
    {
        var allHidPaths = HidTransport.GetHidPaths();
        var devices = allHidPaths
            .Where(path => Profiles.Any(profile => path.Contains(profile.Id, StringComparison.OrdinalIgnoreCase)))
            .Select(path => (Path: path, Device: WindowsDeviceApi.FindUsbDeviceForInterface(path)))
            .Where(entry => entry.Device.HasValue)
            .GroupBy(entry => entry.Device!.Value)
            .Select(group => (Instance: group.Key, Id: WindowsDeviceApi.GetInstanceId(group.Key), Paths: group.Select(entry => entry.Path).ToArray()))
            .ToArray();
        var activeIds = devices.Select(device => device.Id).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        PruneCaches(activeIds);

        var profileTask = Task.WhenAll(devices.Select(device => ReadDeviceAsync(device.Instance, device.Id, device.Paths, cancellationToken)));
        var logitechTask = LogitechHidppReader.ReadAsync(allHidPaths, cancellationToken);
        var razerTask = RazerReader.ReadAsync(allHidPaths, cancellationToken);
        var compxTask = CompxMouseReader.ReadAsync(allHidPaths, cancellationToken);
        var hyperxTask = HyperXHeadsetReader.ReadAsync(allHidPaths, cancellationToken);
        var sonyReadings = SonyControllerReader.Read(allHidPaths);
        await Task.WhenAll(profileTask, logitechTask, razerTask, compxTask, hyperxTask).ConfigureAwait(false);

        return (await profileTask.ConfigureAwait(false)).OfType<UsbDeviceReading>()
            .Concat(await logitechTask.ConfigureAwait(false))
            .Concat(await razerTask.ConfigureAwait(false))
            .Concat(await compxTask.ConfigureAwait(false))
            .Concat(await hyperxTask.ConfigureAwait(false))
            .Concat(sonyReadings)
            .ToArray();
    }

    private static void PruneCaches(HashSet<string> activeIds)
    {
        foreach (var key in FirmwareCache.Keys)
            if (!activeIds.Contains(key))
                FirmwareCache.TryRemove(key, out _);

        foreach (var key in PassiveReadingCache.Keys)
            if (!activeIds.Contains(key))
                PassiveReadingCache.TryRemove(key, out _);

        foreach (var key in PassiveListeners.Keys)
            if (!activeIds.Contains(key) && PassiveListeners.TryRemove(key, out var listener))
                listener.Dispose();
    }

    private static async Task<UsbDeviceReading?> ReadDeviceAsync(uint instance, string? id, string[] paths, CancellationToken token)
    {
        var product = WindowsDeviceApi.GetUsbProductName(instance);
        var profile = id is null ? null : FindProfile(id, product);
        if (profile is null || id is null)
            return null;

        if (profile.ReadOnly && profile.PassiveParser is not null && profile.PassiveInputLength is int expectedLength)
        {
            EnsurePassiveListener(id, profile, paths, expectedLength);
            var cachedReading = GetFreshPassiveReading(id, DateTimeOffset.UtcNow);
            return ToPeripheral(profile, cachedReading) is Peripheral passivePeripheral
                ? new UsbDeviceReading(id, passivePeripheral)
                : null;
        }

        int? firmware = null;
        if (profile.MinimumFirmware.HasValue)
        {
            if (FirmwareCache.TryGetValue(id, out int cachedFirmware))
                firmware = cachedFirmware;
            else if (await ReadReceiverFirmwareAsync(paths, token).ConfigureAwait(false) is int detectedFirmware)
            {
                firmware = detectedFirmware;
                FirmwareCache[id] = detectedFirmware;
            }
        }

        bool firmwareTooOld = firmware.HasValue && profile.MinimumFirmware.HasValue && firmware.Value < profile.MinimumFirmware.Value;
        bool firmwareUnverified = profile.MinimumFirmware.HasValue && !firmware.HasValue;
        var reading = profile.Read is not null && !firmwareTooOld && !firmwareUnverified
            ? await ProbeAsync(profile, paths, token).ConfigureAwait(false) : null;

        string? reason = firmwareTooOld ? $"接收器固件 {firmware:D4}，电量查询需要 {profile.MinimumFirmware:D4} 或以上。"
            : firmwareUnverified ? "无法读取接收器固件版本，已跳过电量查询。"
            : profile.Read is null ? "当前型号的接收器未提供可用的电量接口。" : null;
        return ToPeripheral(profile, reading, reason) is Peripheral peripheral
            ? new UsbDeviceReading(id, peripheral)
            : null;
    }

    private static void EnsurePassiveListener(string id, UsbProfile profile, string[] paths, int inputLength)
    {
        if (PassiveListeners.TryGetValue(id, out var existing))
        {
            if (!existing.IsCompleted)
                return;
            PassiveListeners.TryRemove(id, out _);
            existing.Dispose();
        }

        var parser = profile.PassiveParser!;
        var listener = new HidTransport.PassiveHidListener(paths, profile.UsagePage, profile.Usage, inputLength, frame =>
        {
            if (parser(frame) is BatteryReading reading && StorePassiveReading(id, reading, DateTimeOffset.UtcNow))
                ReadingUpdated?.Invoke();
        });
        if (!PassiveListeners.TryAdd(id, listener))
            listener.Dispose();
    }

    internal static bool StorePassiveReading(string id, BatteryReading reading, DateTimeOffset now)
    {
        bool changed = GetFreshPassiveReading(id, now) != reading;
        PassiveReadingCache[id] = (reading, now);
        return changed;
    }

    private static BatteryReading? GetFreshPassiveReading(string id, DateTimeOffset now) =>
        PassiveReadingCache.TryGetValue(id, out var cached) && now - cached.SeenAt <= PassiveCacheLifetime
            ? cached.Reading : null;

    internal static UsbProfile? FindProfile(string instanceId, string? product) =>
        Profiles.FirstOrDefault(profile => MatchesUsbDevice(instanceId, profile.Id) &&
            (profile.Product is null || string.Equals(profile.Product, product, StringComparison.OrdinalIgnoreCase)));

    private static async Task<BatteryReading?> ProbeAsync(UsbProfile profile, string[] paths, CancellationToken cancellationToken)
    {
        BatteryReading? reading = null;
        foreach (var path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var handle = HidTransport.OpenHidHandle(path, profile.ReadOnly, overlapped: true);
            if (handle.IsInvalid || !HidTransport.TryGetCaps(handle, out var caps) || caps.UsagePage != profile.UsagePage ||
                (profile.Usage.HasValue && caps.Usage != profile.Usage))
                continue;

            try
            {
                reading = await profile.Read!(handle, caps, cancellationToken).ConfigureAwait(false);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            if (reading.HasValue)
                break;
        }

        return reading;
    }

    internal static Peripheral? ToPeripheral(UsbProfile profile, BatteryReading? reading, string? reason = null)
    {
        if (reading is null && profile is { IsReceiver: true, PassiveParser: not null })
        {
            return new Peripheral($"{profile.Name} 接收器", "USB 接收器", null, profile.Kind)
            {
                ReceiverStatus = ReceiverLink.Unconfirmed,
                StatusDetail = "接收器已插入，暂时未收到键盘状态。",
            };
        }

        if (profile.IsReceiver && profile.Kind == PeripheralKind.Headphones && reading is not { Online: true })
        {
            bool offline = reading is { Online: false };
            return new Peripheral($"{profile.Name} 接收器", "USB 接收器", null, profile.Kind)
            {
                ReceiverStatus = offline ? ReceiverLink.Offline : ReceiverLink.Unconfirmed,
                StatusDetail = "接收器已插入。" + (offline ? "接收器报告耳机离线。" : "暂时无法确认耳机是否在线。") + reason,
            };
        }

        if (reading is { Online: false } || (profile.IsReceiver && !reading.HasValue))
            return null;

        return new Peripheral(profile.Name, profile.IsReceiver ? "USB 接收器" : "USB",
            reading?.Percent, profile.Kind, reading?.Charging == true)
        {
            Source = reading is { Percent: not null } ? BatterySource.UsbHid : null,
        };
    }

    private static async Task<int?> ReadReceiverFirmwareAsync(string[] paths, CancellationToken token)
    {
        foreach (var path in paths)
        {
            token.ThrowIfCancellationRequested();
            using var device = HidTransport.OpenHidHandle(path, readOnly: false, overlapped: false);
            if (device.IsInvalid || !HidTransport.TryGetCaps(device, out var caps) || caps.UsagePage != 0xFF22 ||
                caps.Usage != 1 || caps.FeatureLength != 64)
                continue;

            // AA 01 01 requests the receiver's version on the vendor feature collection.
            var report = new byte[64];
            report[0] = 0xAA;
            report[1] = 1;
            report[2] = 1;
            if (!HidTransport.SetFeature(device, report))
                continue;

            await Task.Delay(350, token).ConfigureAwait(false);
            Array.Clear(report);
            report[0] = 0xAA;
            if (HidTransport.GetFeature(device, report) && report[0] == 0xAA && report[1] == 1 &&
                report.Skip(2).Take(4).All(digit => digit <= 9))
                return report[2] * 1000 + report[3] * 100 + report[4] * 10 + report[5];
        }

        return null;
    }

    private static async Task<BatteryReading?> ReadA5Async(SafeFileHandle handle, HidTransport.HidCaps caps, CancellationToken token)
    {
        // The Windows report includes the one-byte report ID before the 64-byte vendor payload.
        // https://github.com/z750sasr/mchose-a5-pro-max-web-driver/blob/main/docs/PROTOCOL.md
        if (caps.FeatureLength != 65)
            return null;
        var request = new byte[caps.FeatureLength];
        request[3] = 2;
        request[4] = 2;
        request[6] = 0x83;
        if (!HidTransport.SetFeature(handle, request))
            return null;

        var reply = new byte[request.Length];
        for (int attempt = 0; attempt < 6; attempt++)
        {
            await Task.Delay(55, token).ConfigureAwait(false);
            Array.Clear(reply);
            if (HidTransport.GetFeature(handle, reply) && ParseA5Battery(reply) is BatteryReading reading)
                return reading;
        }
        return null;
    }

    internal static BatteryReading? ParseA5Battery(ReadOnlySpan<byte> reply) =>
        reply.Length >= 9 && reply[1] == 0xA1 && reply[5] == 0 && reply[6] == 0x83 && reply[8] <= 100
            ? new BatteryReading(true, reply[8], reply[7] is 1 or 2)
            : null;

    private static async Task<BatteryReading?> ReadV9Async(SafeFileHandle handle, HidTransport.HidCaps caps, CancellationToken token)
    {
        // M HUB battery status query on the BLK collection. State 0x1A means the headset is off/asleep.
        // https://github.com/PyFlat/Device-Battery-Info/blob/main/AGENTS.md
        if (caps.InputLength != 64 || caps.OutputLength != 64)
            return null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(950);
        try
        {
            using var stream = new FileStream(handle, FileAccess.ReadWrite, 1, isAsync: true);
            var request = new byte[64];
            request[0] = 0x55;
            request[1] = 0x65;
            request[2] = 0x01;
            await stream.WriteAsync(request, timeout.Token).ConfigureAwait(false);
            var reply = new byte[64];
            while (await stream.ReadAsync(reply, timeout.Token).ConfigureAwait(false) is int length && length >= 4)
            {
                if (ParseV9Battery(reply.AsSpan(0, length)) is BatteryReading reading)
                    return reading;
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        return null;
    }

    internal static BatteryReading? ParseV9Battery(ReadOnlySpan<byte> reply)
    {
        if (reply.Length < 4 || reply[0] != 0x55 || reply[1] != 0x65)
            return null;

        return reply[3] switch
        {
            0x1A => new BatteryReading(false, null, false),
            3 => new BatteryReading(true, null, true),
            2 or 4 when reply[2] <= 100 => new BatteryReading(true, reply[2], false),
            _ => null,
        };
    }

    private static async Task<BatteryReading?> ReadRainyAsync(SafeFileHandle handle, HidTransport.HidCaps caps, CancellationToken token)
    {
        // Rainy75 V2 emits a periodic, unnumbered 256-byte status payload. This path is passive.
        // https://github.com/wushuai0802/myfinder-device-battery/blob/main/docs/compatibility.md
        if (caps.InputLength != 257)
            return null;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(5600);
        try
        {
            using var stream = new FileStream(handle, FileAccess.Read, 1, isAsync: true);
            var reply = new byte[257];
            while (await stream.ReadAsync(reply, timeout.Token).ConfigureAwait(false) == reply.Length)
            {
                if (ParseRainyBattery(reply) is BatteryReading reading)
                    return reading;
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        return null;
    }

    internal static BatteryReading? ParseRainyBattery(ReadOnlySpan<byte> reply) =>
        reply.Length == 257 && reply[0] == 0 && reply[1] == 0xBE && reply[2] == 0xBB &&
        reply[3] is 0 or 6 or 10 or 14 && reply[4] <= 100 && reply[5] <= 2 &&
        reply.Slice(6, 16).Contains((byte)0xED)
            ? new BatteryReading(true, reply[4], reply[5] == 2)
            : null;

    private static bool MatchesUsbDevice(string instanceId, string id) =>
        instanceId.StartsWith($@"USB\{id}\", StringComparison.OrdinalIgnoreCase);

    internal delegate BatteryReading? PassiveReportParser(ReadOnlySpan<byte> report);

    internal sealed record UsbProfile(string Id, string Name, PeripheralKind Kind, ushort UsagePage, ushort? Usage,
        bool IsReceiver, Func<SafeFileHandle, HidTransport.HidCaps, CancellationToken, Task<BatteryReading?>>? Read,
        string? Product = null, int? MinimumFirmware = null, bool ReadOnly = false,
        int? PassiveInputLength = null, PassiveReportParser? PassiveParser = null);

    internal readonly record struct BatteryReading(bool Online, int? Percent, bool Charging);
}

internal readonly record struct UsbDeviceReading(string UsbInstanceId, Peripheral Peripheral);
