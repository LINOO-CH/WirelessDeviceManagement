using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Gaming.Input;
using Windows.Storage.Streams;
using Windows.System.Power;

namespace WirelessDeviceManagement;

internal static class PeripheralDiscovery
{
    private const ushort XboxVendorId = 0x045E;
    private const byte XInputBatteryDevTypeGamepad = 0x00;
    private const byte XInputBatteryTypeDisconnected = 0x00;
    private const byte XInputBatteryTypeUnknown = 0xFF;
    private static readonly ushort[] XboxBluetoothProductIds = [0x02E0, 0x02FD, 0x0B05, 0x0B13, 0x0B22];
    private static readonly string[] XboxBluetoothPidTokens = ["PID&02E0", "PID&02FD", "PID&0B05", "PID&0B13", "PID&0B22"];
    private const string HandsFreeService = @"BTHENUM\{0000111e-0000-1000-8000-00805f9b34fb}_";

    private static readonly Guid MouseClass = new("4d36e96f-e325-11ce-bfc1-08002be10318");
    private static readonly Guid KeyboardClass = new("4d36e96b-e325-11ce-bfc1-08002be10318");
    private static readonly Guid MediaClass = new("4d36e96c-e325-11ce-bfc1-08002be10318");
    private static readonly Guid HidClass = new("745a17a0-74d3-11d0-b6fe-00a0c90f57da");
    private const string DeviceAddress = "System.Devices.Aep.DeviceAddress";
    internal const string IsConnected = "System.Devices.Aep.IsConnected";
    private const string BatteryLife = "System.Devices.BatteryLife";
    private const string BatteryProperty = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    private static readonly string[] BatteryPropertyKeys = [BatteryLife, BatteryProperty];
    private const string Category = "System.Devices.Aep.Category";

    internal static string ConnectedBluetoothSelector(bool lowEnergy) => lowEnergy
        ? BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected)
        : BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected);

    public static async Task<IReadOnlyList<Peripheral>> ReadAsync(CancellationToken token)
    {
        var containerBatteryTask = ReadContainerBatteriesAsync(token);
        var (bluetoothPower, xboxAddresses, usb) = ReadWindowsDevices();
        var bluetoothTask = ReadConnectedBluetoothAsync(bluetoothPower, xboxAddresses, token);
        var hidTask = UsbBatteryReaders.ReadAsync(token);
        await Task.WhenAll(containerBatteryTask, bluetoothTask, hidTask).ConfigureAwait(false);

        var containerBatteries = await containerBatteryTask.ConfigureAwait(false);
        var resolvedUsb = ApplyContainerBatteries(usb, containerBatteries);
        var hidReadings = await hidTask.ConfigureAwait(false);
        var mergedUsb = MergeUsbDevices(resolvedUsb, hidReadings);

        return mergedUsb
            .Concat(await bluetoothTask.ConfigureAwait(false))
            .OrderBy(device => device.ReceiverStatus.HasValue ? 1 : 0)
            .ThenBy(device => device.Battery ?? int.MaxValue)
            .ThenBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    internal static IReadOnlyList<Peripheral> MergeUsbDevices(
        IReadOnlyDictionary<string, Peripheral> systemUsb,
        IReadOnlyList<UsbDeviceReading> hidReadings)
    {
        var result = new List<Peripheral>();
        var hidByInstance = hidReadings
            .GroupBy(entry => entry.UsbInstanceId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Select(entry => entry.Peripheral).ToArray(), StringComparer.OrdinalIgnoreCase);

        foreach (var (instanceId, sysPeripheral) in systemUsb)
        {
            if (!hidByInstance.TryGetValue(instanceId, out var dedicated) || dedicated.Length == 0)
            {
                result.Add(sysPeripheral);
                continue;
            }

            // Multi-slot receivers or dedicated readings with battery / explicit receiver status take precedence.
            if (dedicated.Length > 1 || dedicated[0].Battery.HasValue || dedicated[0].ReceiverStatus.HasValue)
            {
                result.AddRange(dedicated);
                continue;
            }

            // Dedicated wired HID read returned no battery: fall back to Windows system battery when available.
            if (sysPeripheral.Battery.HasValue)
            {
                var preferred = dedicated[0];
                result.Add(preferred with
                {
                    Battery = sysPeripheral.Battery,
                    Source = sysPeripheral.Source ?? BatterySource.WindowsDevice,
                    Kind = preferred.Kind != PeripheralKind.Other ? preferred.Kind : sysPeripheral.Kind,
                });
            }
            else
            {
                result.Add(dedicated[0]);
            }
        }

        foreach (var (instanceId, dedicated) in hidByInstance)
        {
            if (!systemUsb.ContainsKey(instanceId))
                result.AddRange(dedicated);
        }

        return result;
    }

    private static (Dictionary<ulong, (int Percent, BatterySource Source)> Battery, HashSet<ulong> XboxAddresses, Dictionary<string, UsbAggregate> Usb) ReadWindowsDevices()
    {
        var bluetooth = new Dictionary<ulong, (int Percent, BatterySource Source)>();
        var bluetoothContainers = new Dictionary<ulong, Guid>();
        var handsFreeBattery = new Dictionary<Guid, int>();
        var containerBattery = new Dictionary<Guid, int>();
        var xboxContainers = new HashSet<Guid>();
        var usb = new Dictionary<string, UsbAggregate>(StringComparer.OrdinalIgnoreCase);

        foreach (var device in WindowsDeviceApi.EnumeratePresentDevices())
        {
            if (WindowsDeviceApi.GetContainerId(device.Instance) is Guid devContainer &&
                WindowsDeviceApi.GetBattery(device.Instance) is int devBattery)
                containerBattery.TryAdd(devContainer, devBattery);

            if (TryGetBluetoothAddress(device.Id, out ulong address))
            {
                if (WindowsDeviceApi.GetBattery(device.Instance) is int percent)
                    bluetooth.TryAdd(address, (percent, BatterySource.WindowsDevice));
                if (WindowsDeviceApi.GetContainerId(device.Instance) is Guid container)
                    bluetoothContainers.TryAdd(address, container);
            }
            else if (device.Id.StartsWith(HandsFreeService, StringComparison.OrdinalIgnoreCase))
            {
                if (WindowsDeviceApi.GetBattery(device.Instance) is int percent &&
                    WindowsDeviceApi.GetContainerId(device.Instance) is Guid container)
                    handsFreeBattery.TryAdd(container, percent);
            }
            else if (IsXboxBluetoothService(device.Id))
            {
                if (WindowsDeviceApi.GetContainerId(device.Instance) is Guid container)
                    xboxContainers.Add(container);
            }
            else
            {
                AddUsbPeripheral(device, usb);
            }
        }

        foreach (var aggregate in usb.Values)
        {
            if (aggregate.Battery is null && aggregate.ContainerId is Guid cid &&
                containerBattery.TryGetValue(cid, out int fallbackBattery))
                aggregate.Battery = fallbackBattery;
        }

        foreach (var (address, container) in bluetoothContainers)
        {
            if (handsFreeBattery.TryGetValue(container, out int percent))
                bluetooth.TryAdd(address, (percent, BatterySource.BluetoothHandsFree));
        }
        var xboxAddresses = bluetoothContainers.Where(entry => xboxContainers.Contains(entry.Value))
            .Select(entry => entry.Key).ToHashSet();
        return (bluetooth, xboxAddresses, usb);
    }

    private static Dictionary<string, Peripheral> ApplyContainerBatteries(
        Dictionary<string, UsbAggregate> aggregates,
        Dictionary<Guid, int> containerBatteries)
    {
        var result = new Dictionary<string, Peripheral>(StringComparer.OrdinalIgnoreCase);
        foreach (var (rootId, agg) in aggregates)
        {
            int? battery = agg.Battery;
            if (battery is null && agg.ContainerId is Guid cid && containerBatteries.TryGetValue(cid, out int fromContainer))
                battery = fromContainer;

            if (BuildUsbPeripheral(rootId, agg.ProductName, agg.SystemName, agg.ChildKinds, battery) is Peripheral peripheral)
                result[rootId] = peripheral;
        }
        return result;
    }

    internal static Peripheral? BuildUsbPeripheral(
        string rootId,
        string? productName,
        string? systemName,
        IReadOnlyCollection<PeripheralKind> childKinds,
        int? battery)
    {
        if (UsbBatteryReaders.IsDedicatedReceiver(rootId, productName))
        {
            // Preserve the receiver when Windows sees it but its HID collection is unavailable.
            return UsbBatteryReaders.FindProfile(rootId, productName) is { IsReceiver: true, PassiveParser: not null } receiver
                ? UsbBatteryReaders.ToPeripheral(receiver, null) : null;
        }

        var name = productName ?? systemName ?? "USB 外设";
        var kind = ResolveCompositeKind(childKinds, productName ?? systemName);
        bool receiverOnly = !battery.HasValue && (IsReceiverOnlyEvidence(productName) || IsReceiverOnlyEvidence(systemName));

        if (receiverOnly)
        {
            return new Peripheral(name, "USB 接收器", null, kind)
            {
                ReceiverStatus = ReceiverLink.Unconfirmed,
                StatusDetail = "检测到无线接收器，暂时无法确认外设是否在线。",
            };
        }

        if (kind == PeripheralKind.Other && !battery.HasValue)
            return null;

        return new Peripheral(name, "USB", battery, kind)
        {
            Source = battery.HasValue ? BatterySource.WindowsDevice : null,
        };
    }

    private static void AddUsbPeripheral(WindowsDeviceApi.PresentDevice device, Dictionary<string, UsbAggregate> usb)
    {
        if (!IsUsbPeripheralNode(device.Class, device.Id))
            return;

        uint? root = WindowsDeviceApi.FindPhysicalUsbDevice(device.Instance, device.Id);
        if (root is not uint instance)
            return;

        var productName = WindowsDeviceApi.GetUsbProductName(instance);
        var systemName = WindowsDeviceApi.GetDisplayName(instance);
        var rootId = WindowsDeviceApi.GetInstanceId(instance) ?? device.Id;

        var hardwareIds = device.Class == HidClass ? WindowsDeviceApi.GetHardwareAndCompatibleIds(device.Instance) : [];
        var childKind = ClassifyUsbChild(device.Class, hardwareIds);
        var battery = WindowsDeviceApi.GetBattery(instance) ?? WindowsDeviceApi.GetBattery(device.Instance);
        var containerId = WindowsDeviceApi.GetContainerId(instance) ?? WindowsDeviceApi.GetContainerId(device.Instance);

        if (!usb.TryGetValue(rootId, out var aggregate))
        {
            aggregate = new UsbAggregate(productName, systemName, containerId);
            usb[rootId] = aggregate;
        }
        else if (aggregate.ContainerId is null && containerId.HasValue)
        {
            aggregate.ContainerId = containerId;
        }

        if (childKind != PeripheralKind.Other)
            aggregate.ChildKinds.Add(childKind);
        if (aggregate.Battery is null && battery.HasValue)
            aggregate.Battery = battery;
    }

    internal static bool IsUsbPeripheralNode(Guid deviceClass, string instanceId) =>
        deviceClass == MouseClass || deviceClass == KeyboardClass || deviceClass == MediaClass || deviceClass == HidClass ||
        (instanceId.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase) &&
            UsbBatteryReaders.FindProfile(instanceId, null) is { IsReceiver: true, PassiveParser: not null });

    internal static PeripheralKind ClassifyUsbChild(Guid deviceClass, IReadOnlyList<string> hardwareIds)
    {
        foreach (var id in hardwareIds)
        {
            if (id.Contains("HID_DEVICE_UP:0001_U:0005", StringComparison.OrdinalIgnoreCase) ||
                id.Contains("HID_DEVICE_UP:0001_U:0004", StringComparison.OrdinalIgnoreCase) ||
                id.Contains("HID_DEVICE_SYSTEM_GAME", StringComparison.OrdinalIgnoreCase))
                return PeripheralKind.Gamepad;
            if (id.Contains("HID_DEVICE_UP:0001_U:0002", StringComparison.OrdinalIgnoreCase) ||
                id.Contains("HID_DEVICE_SYSTEM_MOUSE", StringComparison.OrdinalIgnoreCase))
                return PeripheralKind.Mouse;
            if (id.Contains("HID_DEVICE_UP:0001_U:0006", StringComparison.OrdinalIgnoreCase) ||
                id.Contains("HID_DEVICE_UP:0001_U:0007", StringComparison.OrdinalIgnoreCase) ||
                id.Contains("HID_DEVICE_SYSTEM_KEYBOARD", StringComparison.OrdinalIgnoreCase))
                return PeripheralKind.Keyboard;
            if (id.Contains("HID_DEVICE_UP:000B_U:0005", StringComparison.OrdinalIgnoreCase) ||
                id.Contains("HID_DEVICE_UP:000B_U:0004", StringComparison.OrdinalIgnoreCase))
                return PeripheralKind.Headphones;
        }

        if (deviceClass == MouseClass)
            return PeripheralKind.Mouse;
        if (deviceClass == KeyboardClass)
            return PeripheralKind.Keyboard;
        return PeripheralKind.Other;
    }

    internal static PeripheralKind ResolveCompositeKind(IReadOnlyCollection<PeripheralKind> childKinds, string? name)
    {
        var distinct = childKinds.Where(kind => kind != PeripheralKind.Other).Distinct().ToArray();
        if (distinct.Length == 1)
            return distinct[0];

        var nameKind = string.IsNullOrWhiteSpace(name) ? PeripheralKind.Other : IdentifyKind(name);
        if (distinct.Length > 1)
        {
            if (nameKind != PeripheralKind.Other && distinct.Contains(nameKind))
                return nameKind;
            if (nameKind != PeripheralKind.Other)
                return nameKind;
            if (distinct.Contains(PeripheralKind.Gamepad))
                return PeripheralKind.Gamepad;
            if (distinct.Contains(PeripheralKind.Headphones))
                return PeripheralKind.Headphones;
            if (distinct.Contains(PeripheralKind.Mouse))
                return PeripheralKind.Mouse;
            if (distinct.Contains(PeripheralKind.Keyboard))
                return PeripheralKind.Keyboard;
        }

        return nameKind;
    }

    internal static bool IsReceiverOnlyEvidence(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;

        if (name.Contains("receiver", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("dongle", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("接收器", StringComparison.Ordinal))
            return true;

        // "2.4G" alone (e.g. "2.4G Wireless" without mouse/keyboard/headset/gamepad) indicates a receiver;
        // "2.4G Wireless Mouse" names an actual peripheral and must not be treated as receiver-only.
        return name.Contains("2.4G", StringComparison.OrdinalIgnoreCase) && IdentifyKind(name) == PeripheralKind.Other;
    }

    private static async Task<Dictionary<Guid, int>> ReadContainerBatteriesAsync(CancellationToken token)
    {
        var map = new Dictionary<Guid, int>();
        try
        {
            var containers = await DeviceInformation.FindAllAsync(
                "System.Devices.BatteryLife:>=0",
                BatteryPropertyKeys,
                DeviceInformationKind.DeviceContainer).AsTask(token).ConfigureAwait(false);
            foreach (var container in containers)
            {
                if (Guid.TryParse(container.Id, out var cid) && GetPropertyBattery(container) is int percent)
                    map[cid] = percent;
            }
        }
        catch (COMException) { }
        catch (UnauthorizedAccessException) { }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        return map;
    }

    private sealed class UsbAggregate(string? productName, string? systemName, Guid? containerId)
    {
        public string? ProductName { get; } = productName;
        public string? SystemName { get; } = systemName;
        public Guid? ContainerId { get; set; } = containerId;
        public HashSet<PeripheralKind> ChildKinds { get; } = [];
        public int? Battery { get; set; }
    }

    internal static bool TryGetBluetoothAddress(string id, out ulong address)
    {
        address = 0;
        if (!id.StartsWith(@"BTHENUM\DEV_", StringComparison.OrdinalIgnoreCase) &&
            !id.StartsWith(@"BTHLE\DEV_", StringComparison.OrdinalIgnoreCase))
            return false;

        var start = id.IndexOf('_') + 1;
        var end = id.IndexOf('\\', start);
        return end - start == 12 && ulong.TryParse(id.AsSpan(start, 12), NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture, out address);
    }

    private static async Task<Peripheral[]> ReadConnectedBluetoothAsync(Dictionary<ulong, (int Percent, BatterySource Source)> windowsPower,
        HashSet<ulong> xboxAddresses, CancellationToken token)
    {
        var classic = FindConnectedAsync(ConnectedBluetoothSelector(lowEnergy: false), token);
        var lowEnergy = FindConnectedAsync(ConnectedBluetoothSelector(lowEnergy: true), token);
        await Task.WhenAll(classic, lowEnergy).ConfigureAwait(false);
        var grouped = (await lowEnergy.ConfigureAwait(false)).Select(device => (Device: device, LowEnergy: true))
            .Concat((await classic.ConfigureAwait(false)).Select(device => (Device: device, LowEnergy: false)))
            .GroupBy(entry => entry.Device.Properties.TryGetValue(DeviceAddress, out var address) && address is string value && value.Length != 0
                ? value.Replace(":", "").Replace("-", "").ToUpperInvariant() : entry.Device.Id)
            .ToArray();
        var connectedXbox = grouped.Select(group => group.Key)
            .Where(key => ulong.TryParse(key, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong address) &&
                xboxAddresses.Contains(address)).Take(2).ToArray();
        var reads = grouped.Select(async group =>
        {
            var name = group.Select(entry => entry.Device.Name).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? "蓝牙设备";
            var battery = group.Select(entry => GetPropertyBattery(entry.Device)).FirstOrDefault(value => value.HasValue);
            BatterySource? source = battery.HasValue ? BatterySource.WindowsDevice : null;
            bool hasAddress = ulong.TryParse(group.Key, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong bluetoothAddress);
            if (battery is null && hasAddress && windowsPower.TryGetValue(bluetoothAddress, out var fromWindows))
                (battery, source) = fromWindows;
            if (battery is null && hasAddress && group.Any(entry => entry.LowEnergy) &&
                await ReadGattBatteryAsync(bluetoothAddress, token).ConfigureAwait(false) is int gattPercent)
            {
                battery = gattPercent;
                source = BatterySource.BluetoothGatt;
            }

            var categories = group
                .Select(entry => entry.Device.Properties.TryGetValue(Category, out var values) ? values as string[] : null)
                .Where(values => values is not null)
                .SelectMany(values => values!)
                .ToArray();
            var kind = ClassifyBluetoothDevice(name, categories);
            if (battery is null && connectedXbox is [var xbox] && group.Key == xbox)
            {
                var (level, charging, levelOnly) = await ReadXboxBatteryAsync(token).ConfigureAwait(false);
                return new Peripheral(name, "蓝牙", level, PeripheralKind.Gamepad, charging)
                {
                    HasBatteryLevelOnly = levelOnly,
                    Source = level.HasValue ? BatterySource.WindowsGameController : null,
                };
            }
            return new Peripheral(name, "蓝牙", battery, kind) { Source = source };
        });
        return await Task.WhenAll(reads).ConfigureAwait(false);
    }

    private static async Task<(int? Battery, bool Charging, bool LevelOnly)> ReadXboxBatteryAsync(CancellationToken token)
    {
        // Windows Gaming Input can take a moment to populate its controller list after startup.
        try
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                var controllers = RawGameController.RawGameControllers.Where(controller => controller.IsWireless &&
                    controller.HardwareVendorId == XboxVendorId && XboxBluetoothProductIds.Contains(controller.HardwareProductId))
                    .Take(2).ToArray();
                if (controllers.Length > 1)
                    break;
                if (controllers is [var controller])
                {
                    var report = controller.TryGetBatteryReport();
                    if (report is null || report.Status is BatteryStatus.NotPresent)
                        break;

                    bool charging = report.Status == BatteryStatus.Charging;
                    if (report.FullChargeCapacityInMilliwattHours is not int full || full <= 0 ||
                        report.RemainingCapacityInMilliwattHours is not int remaining || remaining < 0 || remaining > full)
                        return (null, charging, false);
                    int percent = (int)Math.Round(100d * remaining / full);
                    bool levelOnly = report.DesignCapacityInMilliwattHours is null && report.ChargeRateInMilliwatts is null &&
                        percent is 10 or 40 or 70 or 100;
                    if (levelOnly && percent == 10 && !charging && IsUnreportedXInputBattery(ReadXInputSlots()))
                        return (null, false, false);
                    return (percent, charging, levelOnly);
                }
                if (attempt < 3)
                    await Task.Delay(250, token).ConfigureAwait(false);
            }
        }
        catch (COMException) { }
        catch (UnauthorizedAccessException) { }
        return default;
    }

    private static async Task<DeviceInformation[]> FindConnectedAsync(string selector, CancellationToken token)
    {
        try
        {
            string[] properties = [DeviceAddress, IsConnected, BatteryLife, BatteryProperty, Category];
            var result = await DeviceInformation.FindAllAsync(selector, properties, DeviceInformationKind.AssociationEndpoint)
                .AsTask(token).ConfigureAwait(false);
            return result.Where(device => !device.Properties.TryGetValue(IsConnected, out var connected) || connected is not false).ToArray();
        }
        catch (COMException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }

    private static int? GetPropertyBattery(DeviceInformation device)
    {
        foreach (var key in BatteryPropertyKeys)
        {
            if (!device.Properties.TryGetValue(key, out var value))
                continue;
            var percent = value switch { byte b => b, ushort u => u, uint u => u, int i => (long)i, _ => -1 };
            if (percent is >= 0 and <= 100)
                return (int)percent;
        }
        return null;
    }

    private static async Task<int?> ReadGattBatteryAsync(ulong address, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            using var device = await BluetoothLEDevice.FromBluetoothAddressAsync(address).AsTask(timeout.Token).ConfigureAwait(false);
            if (device?.ConnectionStatus != BluetoothConnectionStatus.Connected)
                return null;

            var services = await device.GetGattServicesForUuidAsync(GattServiceUuids.Battery, BluetoothCacheMode.Cached)
                .AsTask(timeout.Token).ConfigureAwait(false);
            if (services.Status != GattCommunicationStatus.Success)
                return null;
            try
            {
                foreach (var service in services.Services)
                {
                    var result = await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel, BluetoothCacheMode.Cached)
                        .AsTask(timeout.Token).ConfigureAwait(false);
                    if (result.Status != GattCommunicationStatus.Success)
                        continue;
                    foreach (var characteristic in result.Characteristics)
                    {
                        var value = await characteristic.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(timeout.Token).ConfigureAwait(false);
                        if (value.Status != GattCommunicationStatus.Success || value.Value.Length != 1)
                            continue;
                        using var reader = DataReader.FromBuffer(value.Value);
                        int percent = reader.ReadByte();
                        if (percent <= 100)
                            return percent;
                    }
                }
            }
            finally
            {
                foreach (var service in services.Services)
                    service.Dispose();
            }
        }
        catch (COMException) { }
        catch (UnauthorizedAccessException) { }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        return null;
    }

    internal static bool IsXboxBluetoothService(string id)
    {
        bool isBluetoothHid = id.StartsWith(@"BTHENUM\", StringComparison.OrdinalIgnoreCase) ||
            id.StartsWith(@"BTHLEDEVICE\", StringComparison.OrdinalIgnoreCase) ||
            id.StartsWith(@"HID\{00001812-", StringComparison.OrdinalIgnoreCase);
        if (!isBluetoothHid ||
            (!id.Contains("VID&0002045E_", StringComparison.OrdinalIgnoreCase) &&
             !id.Contains("VID&02045E_", StringComparison.OrdinalIgnoreCase)))
            return false;

        return XboxBluetoothPidTokens.Any(token => id.Contains(token, StringComparison.OrdinalIgnoreCase));
    }

    internal static PeripheralKind ClassifyBluetoothDevice(string name, IReadOnlyList<string>? categories)
    {
        if (categories is { Count: > 0 })
        {
            bool sawSpeaker = false;
            foreach (var category in categories)
            {
                if (category.Contains("Gamepad", StringComparison.OrdinalIgnoreCase) ||
                    category.Contains("Joystick", StringComparison.OrdinalIgnoreCase) ||
                    category.Contains("Gaming", StringComparison.OrdinalIgnoreCase))
                    return PeripheralKind.Gamepad;
                if (category.Contains("Mouse", StringComparison.OrdinalIgnoreCase))
                    return PeripheralKind.Mouse;
                if (category.Contains("Keyboard", StringComparison.OrdinalIgnoreCase))
                    return PeripheralKind.Keyboard;
                if (category.Contains("Headphone", StringComparison.OrdinalIgnoreCase) ||
                    category.Contains("Headset", StringComparison.OrdinalIgnoreCase) ||
                    category.Contains("Earbud", StringComparison.OrdinalIgnoreCase))
                    return PeripheralKind.Headphones;
                if (category.Contains("Speaker", StringComparison.OrdinalIgnoreCase))
                    sawSpeaker = true;
            }
            if (sawSpeaker)
                return PeripheralKind.Other;
        }

        return IdentifyKind(name);
    }

    internal static PeripheralKind IdentifyKind(string name)
    {
        if (name.Contains("鼠标") || name.Contains("mouse", StringComparison.OrdinalIgnoreCase))
            return PeripheralKind.Mouse;
        if (name.Contains("键盘") || name.Contains("keyboard", StringComparison.OrdinalIgnoreCase) ||
            name.EndsWith(" KB", StringComparison.OrdinalIgnoreCase))
            return PeripheralKind.Keyboard;
        if (name.Contains("手柄") || name.Contains("gamepad", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Xbox", StringComparison.OrdinalIgnoreCase) || name.Contains("controller", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("DualSense", StringComparison.OrdinalIgnoreCase) || name.Contains("DualShock", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Joy-Con", StringComparison.OrdinalIgnoreCase) || name.Contains("8BitDo", StringComparison.OrdinalIgnoreCase))
            return PeripheralKind.Gamepad;
        bool explicitHeadphone = name.Contains("耳机") || name.Contains("AirPods", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("headphone", StringComparison.OrdinalIgnoreCase) || name.Contains("headset", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("earbud", StringComparison.OrdinalIgnoreCase) || name.Contains("earphone", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("buds", StringComparison.OrdinalIgnoreCase) || name.Contains("WH-1000", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("WF-1000", StringComparison.OrdinalIgnoreCase);
        if (explicitHeadphone)
            return PeripheralKind.Headphones;
        if (name.Contains("speaker", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("soundbar", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("音箱", StringComparison.Ordinal) ||
            name.Contains("音响", StringComparison.Ordinal))
            return PeripheralKind.Other;
        if (name.Contains("Soundcore", StringComparison.OrdinalIgnoreCase))
            return PeripheralKind.Headphones;
        return PeripheralKind.Other;
    }

    internal readonly record struct XInputBatterySlot(uint StateResult, uint BatteryResult, byte BatteryType, byte BatteryLevel);

    internal static bool IsUnreportedXInputBattery(IReadOnlyList<XInputBatterySlot> slots)
    {
        var connected = slots.Where(slot => slot.StateResult == 0).ToArray();
        if (connected.Length != 1)
            return false;

        var slot = connected[0];
        return slot.BatteryResult == 0 &&
            slot.BatteryLevel == 0 &&
            (slot.BatteryType == XInputBatteryTypeDisconnected || slot.BatteryType == XInputBatteryTypeUnknown);
    }

    private static XInputBatterySlot[] ReadXInputSlots()
    {
        var slots = new XInputBatterySlot[4];
        try
        {
            for (uint i = 0; i < 4; i++)
            {
                uint stateResult = XInputGetState(i, out _);
                if (stateResult == 0)
                {
                    uint batteryResult = XInputGetBatteryInformation(i, XInputBatteryDevTypeGamepad, out var info);
                    slots[i] = batteryResult == 0
                        ? new XInputBatterySlot(0, 0, info.BatteryType, info.BatteryLevel)
                        : new XInputBatterySlot(0, batteryResult, 0, 0);
                }
                else
                {
                    slots[i] = new XInputBatterySlot(stateResult, stateResult, 0, 0);
                }
            }
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
        return slots;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputGamepad
    {
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX;
        public short ThumbLY;
        public short ThumbRX;
        public short ThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint PacketNumber;
        public XInputGamepad Gamepad;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputBatteryInfo
    {
        public byte BatteryType;
        public byte BatteryLevel;
    }

    [DllImport("xinput1_4.dll", ExactSpelling = true)]
    private static extern uint XInputGetState(uint userIndex, out XInputState state);

    [DllImport("xinput1_4.dll", ExactSpelling = true)]
    private static extern uint XInputGetBatteryInformation(uint userIndex, byte devType, out XInputBatteryInfo batteryInformation);
}
