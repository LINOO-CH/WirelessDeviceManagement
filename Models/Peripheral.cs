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
        (10, true) => "电量极低",
        (40, true) => "电量较低",
        (70, true) => "电量中等",
        (100, true) => "电量充足",
        (int percent, _) => $"{percent}%",
        _ when ReceiverStatus == ReceiverLink.Offline => "耳机离线",
        _ => "电量未知",
    };

    public string? BatterySourceText => Source switch
    {
        BatterySource.WindowsDevice => "Windows 设备属性",
        BatterySource.BluetoothHandsFree => "蓝牙免提（HFP）",
        BatterySource.BluetoothGatt => "蓝牙低功耗电池服务（GATT）",
        BatterySource.WindowsGameController => "Windows 游戏控制器接口",
        BatterySource.UsbHid => "USB HID",
        _ => null,
    };
}
