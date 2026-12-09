namespace WirelessDeviceManagement;

internal enum PeripheralKind { Other, Headphones, Mouse, Keyboard, Gamepad }
internal enum ReceiverLink { Unconfirmed, Offline }
internal enum BatterySource { WindowsDevice, BluetoothHandsFree, BluetoothGatt, WindowsGameController, UsbHid }

internal sealed record Peripheral(string Name, string Connection, int? Battery, PeripheralKind Kind, bool Charging = false)
{
    public bool HasBatteryLevelOnly { get; init; }
    public BatterySource? Source { get; init; }
    public ReceiverLink? ReceiverStatus { get; init; }
    public string? StatusDetail { get; init; }

    public string BatteryText => (Battery, HasBatteryLevelOnly) switch
    {
        (10, true) => AppStrings.BatteryCritical,
        (40, true) => AppStrings.BatteryLow,
        (70, true) => AppStrings.BatteryMedium,
        (100, true) => AppStrings.BatteryHigh,
        (int percent, _) => $"{percent}%",
        _ when ReceiverStatus == ReceiverLink.Offline => AppStrings.BatteryHeadsetOffline,
        _ => AppStrings.BatteryUnknown,
    };

    public string? BatterySourceText => Source switch
    {
        BatterySource.WindowsDevice => AppStrings.SourceWindowsDevice,
        BatterySource.BluetoothHandsFree => AppStrings.SourceBluetoothHfp,
        BatterySource.BluetoothGatt => AppStrings.SourceBluetoothGatt,
        BatterySource.WindowsGameController => AppStrings.SourceGameController,
        BatterySource.UsbHid => AppStrings.SourceUsbHid,
        _ => null,
    };
}
