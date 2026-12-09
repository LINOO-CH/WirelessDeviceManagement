using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

namespace WirelessDeviceManagement;

internal static class SonyControllerReader
{
    private const string SonyVendorToken = "VID_054C";
    private const ushort GenericDesktopUsagePage = 0x01;
    private const ushort GamepadUsage = 0x05;
    private const int UsbInputReportLength = 64;
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(60);

    private static readonly ConcurrentDictionary<string, (SonyBatteryReading Reading, DateTimeOffset SeenAt)> ReadingCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, HidTransport.PassiveHidListener> Listeners = new(StringComparer.OrdinalIgnoreCase);

    internal static event Action? ReadingUpdated;

    internal static void StopBackgroundListeners()
    {
        foreach (var key in Listeners.Keys)
        {
            if (Listeners.TryRemove(key, out var listener))
                listener.Dispose();
        }
        ReadingCache.Clear();
    }

    public static IReadOnlyList<UsbDeviceReading> Read(string[] allHidPaths)
    {
        var devices = allHidPaths
            .Where(path => path.Contains(SonyVendorToken, StringComparison.OrdinalIgnoreCase))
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

        var readings = new List<UsbDeviceReading>();
        foreach (var device in devices)
        {
            if (device.Id is null)
                continue;

            var productName = WindowsDeviceApi.GetUsbProductName(device.Instance) ?? WindowsDeviceApi.GetDisplayName(device.Instance);
            var family = DetectFamily(device.Id, productName);
            if (family == SonyControllerFamily.Unknown)
                continue;

            EnsureListener(device.Id, family, device.Paths);
            if (ReadingCache.TryGetValue(device.Id, out var cached) &&
                DateTimeOffset.UtcNow - cached.SeenAt <= CacheLifetime)
            {
                var displayName = !string.IsNullOrWhiteSpace(productName)
                    ? productName
                    : family == SonyControllerFamily.DualSense ? "DualSense Wireless Controller" : "DualShock 4 Wireless Controller";
                var peripheral = new Peripheral(displayName, "USB", cached.Reading.Percent, PeripheralKind.Gamepad, cached.Reading.Charging)
                {
                    Source = BatterySource.UsbHid,
                };
                readings.Add(new UsbDeviceReading(device.Id, peripheral));
            }
        }

        return readings;
    }

    private static void PruneCaches(HashSet<string> activeIds)
    {
        foreach (var key in ReadingCache.Keys)
            if (!activeIds.Contains(key))
                ReadingCache.TryRemove(key, out _);

        foreach (var key in Listeners.Keys)
            if (!activeIds.Contains(key) && Listeners.TryRemove(key, out var listener))
                listener.Dispose();
    }

    private static void EnsureListener(string deviceId, SonyControllerFamily family, string[] paths)
    {
        if (Listeners.TryGetValue(deviceId, out var existing))
        {
            if (!existing.IsCompleted)
                return;
            Listeners.TryRemove(deviceId, out _);
            existing.Dispose();
        }

        var listener = new HidTransport.PassiveHidListener(paths, GenericDesktopUsagePage, GamepadUsage, UsbInputReportLength, frame =>
        {
            var parsed = family == SonyControllerFamily.DualSense
                ? ParseDualSenseUsb(frame)
                : ParseDualShock4Usb(frame);
            if (parsed is not SonyBatteryReading reading)
                return;

            bool changed = !ReadingCache.TryGetValue(deviceId, out var previous) || previous.Reading != reading;
            ReadingCache[deviceId] = (reading, DateTimeOffset.UtcNow);
            if (changed)
                ReadingUpdated?.Invoke();
        });

        if (!Listeners.TryAdd(deviceId, listener))
            listener.Dispose();
    }

    internal static SonyControllerFamily DetectFamily(string instanceId, string? productName)
    {
        if (instanceId.Contains("PID_0CE6", StringComparison.OrdinalIgnoreCase) ||
            instanceId.Contains("PID_0DF2", StringComparison.OrdinalIgnoreCase) ||
            (productName is not null && productName.Contains("DualSense", StringComparison.OrdinalIgnoreCase)))
            return SonyControllerFamily.DualSense;

        if (instanceId.Contains("PID_05C4", StringComparison.OrdinalIgnoreCase) ||
            instanceId.Contains("PID_09CC", StringComparison.OrdinalIgnoreCase) ||
            instanceId.Contains("PID_0BA0", StringComparison.OrdinalIgnoreCase) ||
            (productName is not null && productName.Contains("DualShock", StringComparison.OrdinalIgnoreCase)))
            return SonyControllerFamily.DualShock4;

        return SonyControllerFamily.Unknown;
    }

    internal static SonyBatteryReading? ParseDualSenseUsb(ReadOnlySpan<byte> report)
    {
        if (report.Length < 54 || report[0] != 0x01)
            return null;

        byte power = report[53];
        int level = power & 0x0F;
        int state = (power >> 4) & 0x0F;
        if (level > 10)
            return null;

        return state switch
        {
            0x0 => new SonyBatteryReading(Math.Min(100, level * 10 + 5), Charging: false),
            0x1 => new SonyBatteryReading(Math.Min(100, level * 10 + 5), Charging: true),
            0x2 => new SonyBatteryReading(100, Charging: false),
            _ => null,
        };
    }

    internal static SonyBatteryReading? ParseDualShock4Usb(ReadOnlySpan<byte> report)
    {
        if (report.Length < 31 || report[0] != 0x01)
            return null;

        byte power = report[30];
        int level = power & 0x0F;
        bool cableConnected = (power & 0x10) != 0;
        if (cableConnected)
        {
            if (level > 11)
                return null;
            return level >= 11
                ? new SonyBatteryReading(100, Charging: false)
                : new SonyBatteryReading(Math.Min(100, level * 10), Charging: true);
        }

        if (level > 10)
            return null;
        return new SonyBatteryReading(Math.Min(100, level * 10 + 5), Charging: false);
    }

    internal enum SonyControllerFamily { Unknown, DualSense, DualShock4 }

    internal readonly record struct SonyBatteryReading(int Percent, bool Charging);
}
