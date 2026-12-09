using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using WirelessDeviceManagement;

// Lock UI strings to Chinese for existing assertions so CI passes identically on en-US and zh-CN runners.
AppStrings.OverrideChinese = true;

const string sharedReceiver = @"USB\VID_291D&PID_385D\TEST";
var v9Pro = UsbBatteryReaders.FindProfile(sharedReceiver, "MCHOSE V9 PRO");
var v9 = UsbBatteryReaders.FindProfile(sharedReceiver, "MCHOSE V9");
var turbo = UsbBatteryReaders.FindProfile(@"USB\VID_3837&PID_600A\TEST", null);
Expect(v9Pro is { MinimumFirmware: 8, Read: not null }, "V9 Pro firmware gate");
Expect(v9 is { Read: null }, "V9 must not receive V9 Pro commands on a shared ID");
Expect(turbo is { Read: not null }, "V9 Turbo+ receiver");
Expect(UsbBatteryReaders.FindProfile(sharedReceiver, "Unknown product") is null, "unknown shared ID product");
Expect(UsbBatteryReaders.FindProfile(@"USB\VID_3837&PID_6008\TEST", null) is null, "lighting interface exclusion");

var missing = UsbBatteryReaders.ToPeripheral(v9Pro!, null, "固件过旧");
Expect(missing is { Name: "MCHOSE V9 PRO 接收器", ReceiverStatus: ReceiverLink.Unconfirmed, BatteryText: "电量未知" },
    "an unresponsive receiver remains visible with an unconfirmed headset link");
Expect(missing?.StatusDetail?.Contains("固件过旧", StringComparison.Ordinal) == true, "receiver detail");

var offline = UsbBatteryReaders.ParseV9Battery([0x55, 0x65, 80, 0x1A]);
Expect(UsbBatteryReaders.ToPeripheral(v9Pro!, offline) is { ReceiverStatus: ReceiverLink.Offline, BatteryText: "耳机离线" },
    "a receiver can explicitly report the headset offline");

var active = UsbBatteryReaders.ParseV9Battery([0x55, 0x65, 23, 2]);
Expect(UsbBatteryReaders.ToPeripheral(v9Pro!, active) is { Name: "MCHOSE V9 PRO", ReceiverStatus: null, Battery: 23 },
    "a responding headset appears under its own product name");
Expect(UsbBatteryReaders.ParseV9Battery([0x55, 0x65, 99, 3]) is { Online: true, Percent: null, Charging: true },
    "charging state drops a stale percentage");
Expect(UsbBatteryReaders.ParseV9Battery([0x55, 0x65, 101, 2]) is null, "out-of-range report");
Expect(UsbBatteryReaders.ParseV9Battery([0x55, 0x11, 25, 2]) is null, "unrelated HID report");
Expect(UsbBatteryReaders.ParseV9Battery([0x55, 0x65, 25]) is null, "truncated HID report");

var chargingMouse = UsbBatteryReaders.ToPeripheral(
    UsbBatteryReaders.FindProfile(@"USB\VID_2023&PID_F013\TEST", null)!, new(true, 0, true));
Expect(chargingMouse is { BatteryText: "0%", Source: BatterySource.UsbHid },
    "percentage battery display omits charging labels");
using var chargingItem = new DeviceMenuItem(chargingMouse);
Expect(chargingItem.Text?.Contains("0%", StringComparison.Ordinal) == true &&
    !chargingItem.Text.Contains("充电中", StringComparison.Ordinal), "menu row shows percentage without charging indicator");
Expect(chargingItem.ToolTipText is string tooltip && tooltip.Contains("USB 接收器", StringComparison.Ordinal) &&
    tooltip.Contains("读数来自USB HID", StringComparison.Ordinal) &&
    chargingItem.AccessibleName?.Contains("读数来自USB HID", StringComparison.Ordinal) == true,
    "the connection and source are available in the tooltip and to assistive technology");

var chargingHeadset = UsbBatteryReaders.ToPeripheral(v9Pro!, new(true, null, true));
Expect(chargingHeadset is { BatteryText: "电量未知", Source: null },
    "report without a battery percentage shows unknown without charging text");
var chargingController = new Peripheral("Xbox Wireless Controller", "蓝牙", 10, PeripheralKind.Gamepad, Charging: true)
{
    HasBatteryLevelOnly = true,
    Source = BatterySource.WindowsGameController,
};
Expect(chargingController.BatteryText == "电量极低", "level-only battery display omits charging text");
using var missingItem = new DeviceMenuItem(missing);
Expect(missingItem.ToolTipText is string missingTooltip && missingTooltip.Contains("固件过旧", StringComparison.Ordinal) &&
    missing.Source is null && !missingTooltip.Contains("读数来自", StringComparison.Ordinal),
    "an unknown battery shows the reason without a reading source");

var rainyWired = UsbBatteryReaders.FindProfile(@"USB\VID_36B0&PID_3075\TEST", null);
const string rainyReceiverId = @"USB\VID_36B0&PID_3071\TEST";
var rainyDongle = UsbBatteryReaders.FindProfile(rainyReceiverId, null);
Expect(rainyWired is { ReadOnly: true } && rainyDongle is { ReadOnly: true }, "passive Rainy75 profiles are explicitly read-only");
Expect(v9Pro is { ReadOnly: false } && turbo is { ReadOnly: false }, "active query profiles request read-write access");

var a5Normal = new byte[65];
a5Normal[1] = 0xA1;
a5Normal[5] = 0;
a5Normal[6] = 0x83;
a5Normal[7] = 0;
a5Normal[8] = 87;
Expect(UsbBatteryReaders.ParseA5Battery(a5Normal) is { Online: true, Percent: 87, Charging: false }, "A5 normal battery report");
a5Normal[7] = 1;
Expect(UsbBatteryReaders.ParseA5Battery(a5Normal) is { Online: true, Percent: 87, Charging: true }, "A5 charging battery report");
a5Normal[8] = 101;
Expect(UsbBatteryReaders.ParseA5Battery(a5Normal) is null, "A5 out-of-range battery report");
Expect(UsbBatteryReaders.ParseA5Battery([0x00, 0xA1, 0, 0, 0, 0, 0x83]) is null, "A5 truncated report");

var rainyFrame = new byte[257];
rainyFrame[0] = 0;
rainyFrame[1] = 0xBE;
rainyFrame[2] = 0xBB;
rainyFrame[3] = 6;
rainyFrame[4] = 64;
rainyFrame[5] = 2;
rainyFrame[10] = 0xED;
Expect(UsbBatteryReaders.ParseRainyBattery(rainyFrame) is { Online: true, Percent: 64, Charging: true }, "Rainy75 charging frame");
rainyFrame[5] = 0;
Expect(UsbBatteryReaders.ParseRainyBattery(rainyFrame) is { Online: true, Percent: 64, Charging: false }, "Rainy75 normal frame");
rainyFrame[10] = 0;
Expect(UsbBatteryReaders.ParseRainyBattery(rainyFrame) is null, "Rainy75 missing terminator");
Expect(UsbBatteryReaders.ParseRainyBattery(rainyFrame.AsSpan(0, 100)) is null, "Rainy75 wrong length");

Expect(PeripheralDiscovery.IdentifyKind("Galaxy Buds2 Pro") == PeripheralKind.Headphones, "identify earbuds");
Expect(PeripheralDiscovery.IdentifyKind("Sony WH-1000XM5") == PeripheralKind.Headphones, "identify Sony headphones");
Expect(PeripheralDiscovery.IdentifyKind("DualSense Wireless Controller") == PeripheralKind.Gamepad, "identify DualSense");
Expect(PeripheralDiscovery.IdentifyKind("8BitDo Ultimate 2C") == PeripheralKind.Gamepad, "identify 8BitDo gamepad");

Expect(PeripheralDiscovery.IsXboxBluetoothService(@"BTHENUM\{00001124-0000-1000-8000-00805f9b34fb}_VID&0002045e_PID&02e0\7&1"), "Xbox classic Bluetooth");
Expect(PeripheralDiscovery.IsXboxBluetoothService(@"BTHLEDEVICE\{00001812-0000-1000-8000-00805f9b34fb}_DEV_VID&02045E_PID&0B13\8&1"), "Xbox Series BLE");
Expect(!PeripheralDiscovery.IsXboxBluetoothService(@"BTHENUM\{00001124-0000-1000-8000-00805f9b34fb}_VID&0002054c_PID&0ce6\7&1"), "non-Xbox controller");
Expect(PeripheralDiscovery.IsUnreportedXInputBattery([new(0u, 0u, 0, 0), new(1167u, 1167u, 0, 0)]), "unreported XInput Type=0 Level=0 filtered as unknown");
Expect(PeripheralDiscovery.IsUnreportedXInputBattery([new(0u, 0u, 0xFF, 0)]), "unreported XInput Type=0xFF Level=0 filtered as unknown");
Expect(!PeripheralDiscovery.IsUnreportedXInputBattery([new(0u, 1167u, 0, 0)]), "XInputGetBatteryInformation failure must not trigger unknown downgrade");
Expect(!PeripheralDiscovery.IsUnreportedXInputBattery([new(0u, 0u, 2, 0)]), "genuine alkaline empty battery still reported");
Expect(!PeripheralDiscovery.IsUnreportedXInputBattery([new(0u, 0u, 3, 0)]), "genuine NiMH empty battery still reported");
Expect(!PeripheralDiscovery.IsUnreportedXInputBattery([new(0u, 0u, 0, 0), new(0u, 0u, 2, 2)]), "multiple active XInput slots must not downgrade ambiguous controller");

Expect(LoginStartup.TryFormatCommand(@"C:\Tools\WirelessDeviceManagement.exe") == "\"C:\\Tools\\WirelessDeviceManagement.exe\"", "valid startup path");
Expect(LoginStartup.TryFormatCommand(@"C:\Program Files\dotnet\dotnet.exe") is null, "reject dotnet.exe startup path");
Expect(LoginStartup.TryFormatCommand(@"relative\app.exe") is null, "reject relative startup path");

string welcomeTestKey = $@"Software\WirelessDeviceManagement.Tests.{Guid.NewGuid():N}";
string existingUserWelcomeKey = $@"Software\WirelessDeviceManagement.Tests.{Guid.NewGuid():N}";
try
{
    using var welcomeSettings = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(welcomeTestKey);
    using var existingUserSettings = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(existingUserWelcomeKey);
    int prompts = 0;
    bool TryMarkWelcome() => FirstLaunchSettings.TryMarkShown(welcomeSettings);
    bool DeclineStartup()
    {
        prompts++;
        return false;
    }

    Expect(!StartupGuide.OfferStartupOptIn(startupEnabled: true, () => FirstLaunchSettings.TryMarkShown(existingUserSettings), DeclineStartup) && prompts == 0,
        "an app already configured to launch at sign-in stays silent");
    Expect(!StartupGuide.OfferStartupOptIn(startupEnabled: false, () => FirstLaunchSettings.TryMarkShown(existingUserSettings), DeclineStartup) && prompts == 0,
        "an existing user who later disables login startup is not shown the first-launch guide");
    Expect(!StartupGuide.OfferStartupOptIn(startupEnabled: false, TryMarkWelcome, DeclineStartup) && prompts == 1,
        "the first manual launch shows the guide and an unchecked choice leaves login startup off");
    using var reopenedSettings = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(welcomeTestKey, writable: true)!;
    bool UnexpectedPrompt()
    {
        prompts++;
        return true;
    }
    Expect(!StartupGuide.OfferStartupOptIn(false, () => FirstLaunchSettings.TryMarkShown(reopenedSettings), UnexpectedPrompt) && prompts == 1,
        "a later launch reads the saved completion marker and skips the guide");
    Expect(StartupGuide.OfferStartupOptIn(false, () => true, () => true),
        "the first-launch guide can opt in to login startup");
}
finally
{
    Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(welcomeTestKey, throwOnMissingSubKey: false);
    Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(existingUserWelcomeKey, throwOnMissingSubKey: false);
}

Expect(LogitechHidppReader.FindKnownReceiver(@"USB\VID_046D&PID_C548\TEST") is { MaxSlots: 6, DisplayName: "Logi Bolt" }, "Logi Bolt receiver");
Expect(LogitechHidppReader.FindKnownReceiver(@"USB\VID_046D&PID_C52B\TEST") is { MaxSlots: 6 }, "Logitech Unifying receiver");
Expect(LogitechHidppReader.FindKnownReceiver(@"USB\VID_046D&PID_C53F\TEST") is { MaxSlots: 2 }, "Logitech Lightspeed receiver");
Expect(LogitechHidppReader.FindKnownReceiver(@"USB\VID_046D&PID_C54D\TEST") is { MaxSlots: 2 }, "Logitech Lightspeed C54D receiver");
Expect(LogitechHidppReader.FindCompatibleDevice(@"USB\VID_046D&PID_C094\TEST", "G Pro X Superlight") is { IsReceiver: false }, "whitelisted Logitech direct mouse");
Expect(LogitechHidppReader.FindCompatibleDevice(@"USB\VID_046D&PID_9999\TEST", "Logitech Future Lightspeed Receiver") is null, "unknown Logitech PID is rejected even if product name looks like a receiver");
Expect(!UsbBatteryReaders.HasDedicatedReader(@"USB\VID_046D&PID_9999\TEST"), "unknown Logitech PID retains Windows system battery path");
Expect(RazerReader.FindCompatibleDevice(@"USB\VID_1532&PID_00C1\TEST", "Razer Viper V3 Pro") is { TransactionId: 0x1F, IsReceiver: true }, "whitelisted Razer Viper V3 Pro receiver");
Expect(RazerReader.FindCompatibleDevice(@"USB\VID_1532&PID_9999\TEST", "Razer Unknown Wireless") is null, "unknown Razer PID is rejected");
Expect(!UsbBatteryReaders.HasDedicatedReader(@"USB\VID_1532&PID_9999\TEST"), "unknown Razer PID retains Windows system battery path");

Expect(LogitechHidppReader.ParseUnifiedBattery([78, 0x04, 0]) is { Percent: 78, Charging: false, LevelOnly: false }, "HID++ 0x1004 percentage");
Expect(LogitechHidppReader.ParseUnifiedBattery([45, 0x04, 1]) is { Percent: 45, Charging: true, LevelOnly: false }, "HID++ 0x1004 charging");
Expect(LogitechHidppReader.ParseUnifiedBattery([0, 0x04, 0]) is { Percent: 70, Charging: false, LevelOnly: true }, "HID++ 0x1004 level-only bucket");
Expect(LogitechHidppReader.ParseUnifiedBattery([50, 0x04, 9]) is null, "HID++ 0x1004 invalid status");

Expect(LogitechHidppReader.ParseBatteryStatus([62, 50, 0]) is { Percent: 62, Charging: false }, "HID++ 0x1000 percentage");
Expect(LogitechHidppReader.ParseBatteryStatus([0, 0, 1]) is { Percent: null, Charging: true }, "HID++ 0x1000 charging without percentage");
Expect(LogitechHidppReader.ParseBatteryStatus([101, 0, 0]) is null, "HID++ 0x1000 out of range");

Expect(LogitechHidppReader.ParseBatteryVoltage([0x10, 0x5A, 0x00]) is { Percent: 100, Charging: false }, "HID++ 0x1001 full voltage (4186 mV)");
Expect(LogitechHidppReader.ParseBatteryVoltage([0x0E, 0xE3, 0x80]) is { Percent: 50, Charging: true }, "HID++ 0x1001 charging voltage (3811 mV)");
Expect(LogitechHidppReader.ParseBatteryVoltage([0x0E, 0xE3, 0x81]) is { Percent: 50, Charging: false }, "HID++ 0x1001 external full flag");
Expect(LogitechHidppReader.ParseBatteryVoltage([0x03, 0xE8, 0x00]) is null, "HID++ 0x1001 invalid voltage");

Expect(LogitechHidppReader.IsErrorFrame([0x11, 0x01, 0xFF, 0x05, 0x1A, 0x03, 0x00], 0x01, 0x05, 0x1A), "HID++ 2.0 error frame");
Expect(LogitechHidppReader.IsErrorFrame([0x10, 0x01, 0x8F, 0x00, 0x00, 0x00, 0x00], 0x01, 0x05, 0x1A), "HID++ 1.0 error frame");
Expect(!LogitechHidppReader.IsErrorFrame([0x11, 0x01, 0x05, 0x1A, 0x50, 0x04, 0x00], 0x01, 0x05, 0x1A), "HID++ normal reply is not error");
Expect(LogitechHidppReader.MapDeviceType(3, "MX Master 3S") == PeripheralKind.Mouse, "HID++ mouse device type");
Expect(LogitechHidppReader.MapDeviceType(0, "MX Keys") == PeripheralKind.Keyboard, "HID++ keyboard device type");

var validLogiCollection = new HidTransport.HidCollectionInfo(0xFF00, 0x0002, 20, 20, 0, [0x11], [0x11], []);
var wrongUsageLogiCollection = new HidTransport.HidCollectionInfo(0xFF00, 0x0001, 20, 20, 0, [0x11], [0x11], []);
var wrongReportIdLogiCollection = new HidTransport.HidCollectionInfo(0xFF00, 0x0002, 20, 20, 0, [0x10], [0x10], []);
Expect(LogitechHidppReader.IsCompatibleCollection(validLogiCollection), "valid HID++ 2.0 long report collection");
Expect(!LogitechHidppReader.IsCompatibleCollection(wrongUsageLogiCollection), "rejects non-0x0002 Logitech vendor usage");
Expect(!LogitechHidppReader.IsCompatibleCollection(wrongReportIdLogiCollection), "rejects Logitech collection without Report ID 0x11");

var logiUnknownTransport = new MockLogitechTransport(validLogiCollection);
var logiUnknownReadings = LogitechHidppReader.ReadDeviceAsync(
    @"USB\VID_046D&PID_9999\TEST", "Logitech Future Lightspeed Receiver", ["hid://logi-unknown"],
    logiUnknownTransport, CancellationToken.None, slotCache: new ConcurrentDictionary<string, LogitechHidppReader.CachedSlot>()).GetAwaiter().GetResult();
Expect(logiUnknownReadings.Count == 0 && logiUnknownTransport.OpenCount == 0 && logiUnknownTransport.WriteCount == 0,
    "unknown Logitech PID performs zero opens and zero writes");

var logiSharedCatalog = new LogitechHidppReader.DeviceSpec[]
{
    new("VID_046D&PID_C548", "Logi Bolt", 2, IsReceiver: true, RequiredProduct: "Logi Bolt Receiver"),
};
var logiMismatchTransport = new MockLogitechTransport(validLogiCollection);
var logiMismatchReadings = LogitechHidppReader.ReadDeviceAsync(
    @"USB\VID_046D&PID_C548\TEST", "Unrelated Shared Device", ["hid://logi-shared"],
    logiMismatchTransport, CancellationToken.None, catalog: logiSharedCatalog,
    slotCache: new ConcurrentDictionary<string, LogitechHidppReader.CachedSlot>()).GetAwaiter().GetResult();
Expect(logiMismatchReadings.Count == 0 && logiMismatchTransport.OpenCount == 0 && logiMismatchTransport.WriteCount == 0,
    "shared Logitech VID/PID with mismatched product name performs zero writes");

var logiWrongCapsTransport = new MockLogitechTransport(wrongReportIdLogiCollection);
var logiWrongCapsReadings = LogitechHidppReader.ReadDeviceAsync(
    @"USB\VID_046D&PID_C548\TEST", "Logi Bolt Receiver", ["hid://logi-badcaps"],
    logiWrongCapsTransport, CancellationToken.None,
    slotCache: new ConcurrentDictionary<string, LogitechHidppReader.CachedSlot>()).GetAwaiter().GetResult();
Expect(logiWrongCapsReadings.Count == 0 && logiWrongCapsTransport.OpenCount == 0 && logiWrongCapsTransport.WriteCount == 0,
    "whitelisted Logitech device with mismatched HID collection performs zero writes");

var logiValidTransport = new MockLogitechTransport(validLogiCollection, respondToSlot: 1, batteryPercent: 78, charging: true, deviceName: "MX Master 3S");
var logiValidReadings = LogitechHidppReader.ReadDeviceAsync(
    @"USB\VID_046D&PID_C548\TEST", "Logi Bolt Receiver", ["hid://logi-bolt"],
    logiValidTransport, CancellationToken.None,
    slotCache: new ConcurrentDictionary<string, LogitechHidppReader.CachedSlot>()).GetAwaiter().GetResult();
Expect(logiValidReadings.Count == 1 &&
    logiValidReadings[0].Peripheral is { Name: "MX Master 3S", Connection: "Logi Bolt 接收器", Battery: 78, Charging: true, Kind: PeripheralKind.Mouse, Source: BatterySource.UsbHid } &&
    logiValidTransport.SawPingBeforeBattery,
    "whitelisted Logitech Bolt receiver pings HID++ 2.0 and reads battery through vendor channel");

var logiDirectTransport = new MockLogitechTransport(validLogiCollection, respondToSlot: 0xFF, batteryPercent: 65, charging: false, deviceName: "G Pro X Superlight");
var logiDirectReadings = LogitechHidppReader.ReadDeviceAsync(
    @"USB\VID_046D&PID_C094\TEST", "G Pro X Superlight", ["hid://logi-direct"],
    logiDirectTransport, CancellationToken.None,
    slotCache: new ConcurrentDictionary<string, LogitechHidppReader.CachedSlot>()).GetAwaiter().GetResult();
Expect(logiDirectReadings.Count == 1 &&
    logiDirectReadings[0].Peripheral is { Name: "G Pro X Superlight", Connection: "USB", Battery: 65, Charging: false, Source: BatterySource.UsbHid } &&
    logiDirectTransport.WrittenIndices.All(idx => idx == 0xFF),
    "whitelisted Logitech direct mouse queries only 0xFF without speculative slot probing");

// T-016: Logitech transient open failure & timeout recovery vs explicit unsupported caching
var logiRecoveryCache = new ConcurrentDictionary<string, LogitechHidppReader.CachedSlot>();
var logiRecoveryUnsupported = new ConcurrentDictionary<string, byte>();
var logiFlakyTransport = new MockLogitechTransport(validLogiCollection, respondToSlot: 0xFF, batteryPercent: 72, deviceName: "G Pro Wireless")
{
    FailOpenCount = 1,
    DropRepliesCount = 1,
};
var logiAttempt1 = LogitechHidppReader.ReadDeviceAsync(
    @"USB\VID_046D&PID_C088\FLAKY", "G Pro Wireless", ["hid://logi-flaky"],
    logiFlakyTransport, CancellationToken.None, slotCache: logiRecoveryCache, unsupportedCache: logiRecoveryUnsupported).GetAwaiter().GetResult();
var logiAttempt2 = LogitechHidppReader.ReadDeviceAsync(
    @"USB\VID_046D&PID_C088\FLAKY", "G Pro Wireless", ["hid://logi-flaky"],
    logiFlakyTransport, CancellationToken.None, slotCache: logiRecoveryCache, unsupportedCache: logiRecoveryUnsupported).GetAwaiter().GetResult();
var logiAttempt3 = LogitechHidppReader.ReadDeviceAsync(
    @"USB\VID_046D&PID_C088\FLAKY", "G Pro Wireless", ["hid://logi-flaky"],
    logiFlakyTransport, CancellationToken.None, slotCache: logiRecoveryCache, unsupportedCache: logiRecoveryUnsupported).GetAwaiter().GetResult();
Expect(logiAttempt1.Count == 0 && logiAttempt2.Count == 0 && logiAttempt3.Count == 1 && logiAttempt3[0].Peripheral.Battery == 72,
    "Logitech recovers on the same connection after transient open failure and timeout");

var logiUnsupportedCache = new ConcurrentDictionary<string, byte>();
var logiUnsupportedTransport = new MockLogitechTransport(validLogiCollection, respondToSlot: 0xFF, supportBatteryFeatures: false);
_ = LogitechHidppReader.ReadDeviceAsync(
    @"USB\VID_046D&PID_C088\NOBAT", "G Pro Wireless", ["hid://logi-nobat"],
    logiUnsupportedTransport, CancellationToken.None, slotCache: new(), unsupportedCache: logiUnsupportedCache).GetAwaiter().GetResult();
int writesAfterExplicitUnsupported = logiUnsupportedTransport.WriteCount;
_ = LogitechHidppReader.ReadDeviceAsync(
    @"USB\VID_046D&PID_C088\NOBAT", "G Pro Wireless", ["hid://logi-nobat"],
    logiUnsupportedTransport, CancellationToken.None, slotCache: new(), unsupportedCache: logiUnsupportedCache).GetAwaiter().GetResult();
Expect(writesAfterExplicitUnsupported > 0 && logiUnsupportedTransport.WriteCount == writesAfterExplicitUnsupported,
    "Logitech caches explicit no-battery feature replies and skips future writes");

var pairedDeviceCache = new ConcurrentDictionary<string, LogitechHidppReader.CachedSlot>();
var pairedUnsupportedCache = new ConcurrentDictionary<string, byte>();
IReadOnlyList<UsbDeviceReading> ReadPairedLogitech(MockLogitechTransport transport) => LogitechHidppReader.ReadDeviceAsync(
    @"USB\VID_046D&PID_C548\REPAIR", "Logi Bolt Receiver", ["hid://logi-repair"], transport, CancellationToken.None,
    catalog: logiSharedCatalog, slotCache: pairedDeviceCache, unsupportedCache: pairedUnsupportedCache).GetAwaiter().GetResult();

Expect(ReadPairedLogitech(new MockLogitechTransport(validLogiCollection, respondToSlot: 1, supportBatteryFeatures: false)).Count == 0,
    "Logitech receiver has no reading for the original device without battery support");
var firstPairedMouse = new MockLogitechTransport(validLogiCollection, respondToSlot: 1, batteryPercent: 78, deviceName: "MX Master 3S");
Expect(ReadPairedLogitech(firstPairedMouse) is [{ Peripheral: { Name: "MX Master 3S", Battery: 78 } }] &&
    firstPairedMouse.SawPingBeforeBattery, "Logitech reads a supported device paired to the same slot as an unsupported device");
var replacementMouse = new MockLogitechTransport(validLogiCollection, respondToSlot: 1, batteryPercent: 54, deviceName: "MX Anywhere 3S");
Expect(ReadPairedLogitech(replacementMouse) is [{ Peripheral: { Name: "MX Anywhere 3S", Battery: 54 } }] &&
    replacementMouse.SawPingBeforeBattery, "Logitech identifies a replacement device even when its battery feature uses the same index");

var sampleDevices = new[]
{
    new Peripheral("MCHOSE A5", "USB 接收器", 18, PeripheralKind.Mouse),
    new Peripheral("Rainy75 V2", "USB", 82, PeripheralKind.Keyboard, Charging: true),
};
Expect(TrayIconFactory.SummarizeState(sampleDevices) is (18, true), "tray icon state summary");
using var trayIcon = TrayIconFactory.Create(sampleDevices);
Expect(trayIcon.Width >= 16 && trayIcon.Height >= 16, "tray icon generation");
Expect(TrayController.FormatTrayTooltip(null) == "无线设备", "null tray tooltip");
Expect(TrayController.FormatTrayTooltip([]) == "无线设备 — 没有已连接的外设", "empty tray tooltip");
Expect(TrayController.FormatTrayTooltip(sampleDevices).Contains("18%", StringComparison.Ordinal), "summary tray tooltip");
var longTooltip = TrayController.FormatTrayTooltip([new Peripheral(new string('A', 80), "蓝牙", 50, PeripheralKind.Headphones)]);
Expect(longTooltip.Length <= 63 && longTooltip.EndsWith('…'), "tray tooltip respects 63-char limit");

var palette = TrayTheme.Current();
using (var surface = new System.Drawing.Bitmap(360, 180))
using (var g = System.Drawing.Graphics.FromImage(surface))
{
    using var header = new MenuHeaderItem("外设电量", "2 台已连接");
    header.Render(g, new System.Drawing.Rectangle(0, 0, FluentContextMenu.BaseWidth, 32), palette);
    using var row = new DeviceMenuItem(sampleDevices[0]);
    row.Render(g, new System.Drawing.Rectangle(0, 32, FluentContextMenu.BaseWidth, 54), palette);
    using var chargingRow = new DeviceMenuItem(sampleDevices[1]);
    chargingRow.Render(g, new System.Drawing.Rectangle(0, 86, FluentContextMenu.BaseWidth, 54), palette);
    using var action = new ActionMenuItem("立即刷新", "\uE72C") { Checked = true };
    action.Render(g, new System.Drawing.Rectangle(0, 140, FluentContextMenu.BaseWidth, 34), palette);
}

using (var menu = new FluentContextMenu
{
    Renderer = new DeviceMenuRenderer(),
    ShowImageMargin = false,
    ShowCheckMargin = false,
})
{
    menu.Items.Add(new MenuHeaderItem("外设电量", "2 台已连接"));
    menu.Items.Add(new DeviceMenuItem(sampleDevices[0]));
    menu.Items.Add(new DeviceMenuItem(sampleDevices[1]));
    menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
    menu.Items.Add(new ActionMenuItem("立即刷新", "\uE72C"));
    _ = menu.Handle;
    menu.PerformLayout();
    var preferred = menu.GetPreferredSize(System.Drawing.Size.Empty);
    Expect(preferred.Width == menu.TargetWidth && preferred.Height > 0,
        "FluentContextMenu preserves full target width so right-side battery metrics are never clipped");
    foreach (System.Windows.Forms.ToolStripItem item in menu.Items)
    {
        if (item is MenuHeaderItem or DeviceMenuItem or ActionMenuItem)
            Expect(item.GetPreferredSize(System.Drawing.Size.Empty).Width <= preferred.Width,
                $"{item.GetType().Name} fits inside FluentContextMenu width");
    }
}

var razerReq = RazerReader.BuildCommandReport(0x1F, 0x07, 0x80);
Expect(razerReq.Length == 91 && razerReq[89] == RazerReader.ComputeChecksum(razerReq), "Razer request layout and XOR checksum");
var razerReply = RazerReader.BuildCommandReport(0x1F, 0x07, 0x80);
razerReply[1] = 0x02;
razerReply[10] = 204; // 80%
razerReply[89] = RazerReader.ComputeChecksum(razerReply);
Expect(RazerReader.ParseBatteryReply(razerReply, 0x1F) == 80, "Razer 80% battery reply");
Expect(RazerReader.ParseBatteryReply(razerReply, 0x3F) is null, "Razer mismatched transaction ID rejected");
razerReply[89] ^= 0x01;
Expect(RazerReader.ParseBatteryReply(razerReply, 0x1F) is null, "Razer corrupted checksum rejected");
var razerChargeReply = RazerReader.BuildCommandReport(0x3F, 0x07, 0x84);
razerChargeReply[1] = 0x02;
razerChargeReply[10] = 1;
razerChargeReply[89] = RazerReader.ComputeChecksum(razerChargeReply);
Expect(RazerReader.ParseChargingReply(razerChargeReply, 0x3F) == true, "Razer charging reply");
razerChargeReply[10] = 0;
razerChargeReply[89] = RazerReader.ComputeChecksum(razerChargeReply);
Expect(RazerReader.ParseChargingReply(razerChargeReply, 0x3F) == false, "Razer discharging reply");

var validRazerMouseCollection = new HidTransport.HidCollectionInfo(0x0001, 0x0002, 0, 0, 91, [], [], [0x00]);
var validRazerVendorCollection = new HidTransport.HidCollectionInfo(0xFF00, 0x0001, 0, 0, 91, [], [], [0x00]);
var consumerRazerCollection = new HidTransport.HidCollectionInfo(0x000C, 0x0001, 0, 0, 91, [], [], [0x00]);
var wrongReportIdRazerCollection = new HidTransport.HidCollectionInfo(0xFF00, 0x0001, 0, 0, 91, [], [], [0x07]);
Expect(RazerReader.IsCompatibleCollection(validRazerMouseCollection), "Razer primary mouse 91-byte Feature collection accepted");
Expect(RazerReader.IsCompatibleCollection(validRazerVendorCollection), "Razer vendor 91-byte Feature collection accepted");
Expect(!RazerReader.IsCompatibleCollection(consumerRazerCollection), "Razer consumer control collection rejected");
Expect(!RazerReader.IsCompatibleCollection(wrongReportIdRazerCollection), "Razer non-0x00 Feature report ID rejected");

var razerUnknownTransport = new MockRazerTransport(validRazerMouseCollection);
var razerUnknownReading = RazerReader.ReadDeviceAsync(
    @"USB\VID_1532&PID_9999\TEST", "Razer Unknown Mouse", ["hid://razer-unknown"],
    razerUnknownTransport, CancellationToken.None,
    unsupportedCache: new ConcurrentDictionary<string, byte>(), pollDelayMs: 0).GetAwaiter().GetResult();
Expect(razerUnknownReading is null && razerUnknownTransport.OpenCount == 0 && razerUnknownTransport.WriteCount == 0,
    "unknown Razer PID performs zero opens and zero writes");

var razerSharedCatalog = new RazerReader.RazerDeviceSpec[]
{
    new("VID_1532&PID_00C1", "Razer Viper V3 Pro", PeripheralKind.Mouse, 0x1F, IsReceiver: true, RequiredProduct: "Razer Viper V3 Pro"),
};
var razerMismatchTransport = new MockRazerTransport(validRazerMouseCollection);
var razerMismatchReading = RazerReader.ReadDeviceAsync(
    @"USB\VID_1532&PID_00C1\TEST", "Different Product Name", ["hid://razer-shared"],
    razerMismatchTransport, CancellationToken.None, catalog: razerSharedCatalog,
    unsupportedCache: new ConcurrentDictionary<string, byte>(), pollDelayMs: 0).GetAwaiter().GetResult();
Expect(razerMismatchReading is null && razerMismatchTransport.OpenCount == 0 && razerMismatchTransport.WriteCount == 0,
    "shared Razer VID/PID with mismatched product name performs zero writes");

var razerWrongCapsTransport = new MockRazerTransport(consumerRazerCollection);
var razerWrongCapsReading = RazerReader.ReadDeviceAsync(
    @"USB\VID_1532&PID_00C1\TEST", "Razer Viper V3 Pro", ["hid://razer-badcaps"],
    razerWrongCapsTransport, CancellationToken.None,
    unsupportedCache: new ConcurrentDictionary<string, byte>(), pollDelayMs: 0).GetAwaiter().GetResult();
Expect(razerWrongCapsReading is null && razerWrongCapsTransport.OpenCount == 0 && razerWrongCapsTransport.WriteCount == 0,
    "whitelisted Razer device with mismatched HID collection performs zero writes");

var razerValidTransport = new MockRazerTransport(validRazerMouseCollection, expectedTxId: 0x1F, rawBattery: 204, charging: true);
var razerValidReading = RazerReader.ReadDeviceAsync(
    @"USB\VID_1532&PID_00C1\TEST", "Razer Viper V3 Pro", ["hid://razer-v3pro"],
    razerValidTransport, CancellationToken.None,
    unsupportedCache: new ConcurrentDictionary<string, byte>(), pollDelayMs: 0).GetAwaiter().GetResult();
Expect(razerValidReading is { Peripheral: { Name: "Razer Viper V3 Pro", Connection: "USB 接收器", Battery: 80, Charging: true, Kind: PeripheralKind.Mouse, Source: BatterySource.UsbHid } } &&
    razerValidTransport.WrittenTxIds.Count == 2 &&
    razerValidTransport.WrittenTxIds.All(tx => tx == 0x1F),
    "whitelisted Razer Viper V3 Pro uses only its deterministic 0x1F transaction ID and reads battery + charging");

// T-016: Razer transient open failure & timeout recovery vs explicit StatusNotSupported caching
var razerFlakyCache = new ConcurrentDictionary<string, byte>();
var razerFlakyTransport = new MockRazerTransport(validRazerMouseCollection, expectedTxId: 0x1F, rawBattery: 153)
{
    FailOpenCount = 1,
    TimeoutRepliesCount = 1,
};
var razerAttempt1 = RazerReader.ReadDeviceAsync(
    @"USB\VID_1532&PID_00C0\FLAKY", "Razer Viper V3 Pro", ["hid://razer-flaky"],
    razerFlakyTransport, CancellationToken.None, unsupportedCache: razerFlakyCache, pollDelayMs: 0).GetAwaiter().GetResult();
var razerAttempt2 = RazerReader.ReadDeviceAsync(
    @"USB\VID_1532&PID_00C0\FLAKY", "Razer Viper V3 Pro", ["hid://razer-flaky"],
    razerFlakyTransport, CancellationToken.None, unsupportedCache: razerFlakyCache, pollDelayMs: 0).GetAwaiter().GetResult();
var razerAttempt3 = RazerReader.ReadDeviceAsync(
    @"USB\VID_1532&PID_00C0\FLAKY", "Razer Viper V3 Pro", ["hid://razer-flaky"],
    razerFlakyTransport, CancellationToken.None, unsupportedCache: razerFlakyCache, pollDelayMs: 0).GetAwaiter().GetResult();
Expect(razerAttempt1 is null && razerAttempt2 is null && razerAttempt3 is { Peripheral.Battery: 60 },
    "Razer recovers on the same connection after transient open failure and timeout");

var razerUnsupportedCache = new ConcurrentDictionary<string, byte>();
var razerUnsupportedTransport = new MockRazerTransport(validRazerMouseCollection, expectedTxId: 0x1F, forceNotSupported: true);
_ = RazerReader.ReadDeviceAsync(
    @"USB\VID_1532&PID_00C0\UNSUP", "Razer Viper V3 Pro", ["hid://razer-unsup"],
    razerUnsupportedTransport, CancellationToken.None, unsupportedCache: razerUnsupportedCache, pollDelayMs: 0).GetAwaiter().GetResult();
int razerWritesAfterNotSupported = razerUnsupportedTransport.WriteCount;
_ = RazerReader.ReadDeviceAsync(
    @"USB\VID_1532&PID_00C0\UNSUP", "Razer Viper V3 Pro", ["hid://razer-unsup"],
    razerUnsupportedTransport, CancellationToken.None, unsupportedCache: razerUnsupportedCache, pollDelayMs: 0).GetAwaiter().GetResult();
Expect(razerWritesAfterNotSupported == 1 && razerUnsupportedTransport.WriteCount == 1,
    "Razer caches explicit StatusNotSupported and skips future writes");

Expect(SonyControllerReader.DetectFamily(@"USB\VID_054C&PID_0CE6\TEST", null) == SonyControllerReader.SonyControllerFamily.DualSense, "DualSense PID detection");
Expect(SonyControllerReader.DetectFamily(@"USB\VID_054C&PID_FFFF\TEST", "DualSense Wireless Controller") == SonyControllerReader.SonyControllerFamily.DualSense, "DualSense adaptive name detection");
Expect(SonyControllerReader.DetectFamily(@"USB\VID_054C&PID_09CC\TEST", null) == SonyControllerReader.SonyControllerFamily.DualShock4, "DualShock 4 detection");
var ds5Report = new byte[64];
ds5Report[0] = 0x01;
ds5Report[53] = 0x07; // discharging, level 7 -> 75%
Expect(SonyControllerReader.ParseDualSenseUsb(ds5Report) is { Percent: 75, Charging: false }, "DualSense discharging parse");
ds5Report[53] = 0x14; // charging, level 4 -> 45%
Expect(SonyControllerReader.ParseDualSenseUsb(ds5Report) is { Percent: 45, Charging: true }, "DualSense charging parse");
ds5Report[53] = 0x2A; // full
Expect(SonyControllerReader.ParseDualSenseUsb(ds5Report) is { Percent: 100, Charging: false }, "DualSense full parse");
var ds4Report = new byte[64];
ds4Report[0] = 0x01;
ds4Report[30] = 0x16; // cable connected, level 6 -> 60% charging
Expect(SonyControllerReader.ParseDualShock4Usb(ds4Report) is { Percent: 60, Charging: true }, "DualShock 4 charging parse");
ds4Report[30] = 0x1B; // cable connected, level 11 -> 100% full
Expect(SonyControllerReader.ParseDualShock4Usb(ds4Report) is { Percent: 100, Charging: false }, "DualShock 4 full parse");
ds4Report[30] = 0x05; // battery only, level 5 -> 55%
Expect(SonyControllerReader.ParseDualShock4Usb(ds4Report) is { Percent: 55, Charging: false }, "DualShock 4 discharging parse");

// T-014: PassiveHidListener immediate dispose, wait-cancel dispose, and reconnect
for (int i = 0; i < 10; i++)
{
    var immediateEmpty = new HidTransport.PassiveHidListener([], 0xFF60, 0x61, 257, _ => { });
    immediateEmpty.Dispose();
    immediateEmpty.Completion.GetAwaiter().GetResult();
}

var waitStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var waitingListener = new HidTransport.PassiveHidListener(async token =>
{
    waitStarted.TrySetResult();
    await Task.Delay(Timeout.InfiniteTimeSpan, token);
});
Expect(waitStarted.Task.Wait(TimeSpan.FromSeconds(2)), "passive listener starts waiting");
waitingListener.Dispose();
waitingListener.Dispose(); // idempotent dispose
Expect(waitingListener.Completion.Wait(TimeSpan.FromSeconds(2)), "waiting passive listener exits cleanly on dispose");

int reconnectedReading = -1;
var reconnectedGotFrame = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var reconnectedListener = new HidTransport.PassiveHidListener(token =>
{
    reconnectedReading = 88;
    reconnectedGotFrame.TrySetResult();
    return Task.CompletedTask;
});
Expect(reconnectedGotFrame.Task.Wait(TimeSpan.FromSeconds(2)) && reconnectedReading == 88, "reconnected passive listener receives new readings");
reconnectedListener.Dispose();
reconnectedListener.Completion.GetAwaiter().GetResult();

// T-015: Standard Windows battery property parsing & USB system fallback / merge
Expect(WindowsDeviceApi.ParseBatteryProperty(0x03, [0]) == 0, "standard byte battery 0%");
Expect(WindowsDeviceApi.ParseBatteryProperty(0x03, [100]) == 100, "standard byte battery 100%");
Expect(WindowsDeviceApi.ParseBatteryProperty(0x03, [255]) is null, "standard byte battery 255 treated as unknown");
Expect(WindowsDeviceApi.ParseBatteryProperty(0x07, BitConverter.GetBytes(0u)) == 0, "standard uint32 battery 0%");
Expect(WindowsDeviceApi.ParseBatteryProperty(0x07, BitConverter.GetBytes(100u)) == 100, "standard uint32 battery 100%");
Expect(WindowsDeviceApi.ParseBatteryProperty(0x07, BitConverter.GetBytes(101u)) is null, "standard uint32 battery >100 rejected");

Expect(!UsbBatteryReaders.IsDedicatedReceiver(sharedReceiver, "Unknown Shared Product"), "shared VID/PID unknown product is not skipped by generic USB path");
Expect(UsbBatteryReaders.IsDedicatedReceiver(sharedReceiver, "MCHOSE V9 PRO"), "matched shared VID/PID receiver is handled by dedicated path");
var sharedUnknownUsb = PeripheralDiscovery.BuildUsbPeripheral(sharedReceiver, "Unknown Shared Mouse", null, [PeripheralKind.Mouse], 62);
Expect(sharedUnknownUsb is { Name: "Unknown Shared Mouse", Battery: 62, Source: BatterySource.WindowsDevice, ReceiverStatus: null },
    "shared VID/PID unknown model retains Windows standard battery reading");

var rainyPending = UsbBatteryReaders.ToPeripheral(rainyDongle!, null);
var rainySystem = PeripheralDiscovery.BuildUsbPeripheral(rainyReceiverId, "Rainy75", null, [PeripheralKind.Keyboard], 61);
Expect(rainyPending is { ReceiverStatus: ReceiverLink.Unconfirmed, Battery: null, Kind: PeripheralKind.Keyboard } &&
    rainySystem == rainyPending && TrayController.CountOnlinePeripherals([rainyPending]) == 0,
    "Rainy75 retains an unconfirmed receiver row whether the passive listener has no frame or only Windows sees the receiver");
rainyFrame[10] = 0xED;
var rainyReported = UsbBatteryReaders.ToPeripheral(rainyDongle!, UsbBatteryReaders.ParseRainyBattery(rainyFrame));
Expect(rainyReported is { ReceiverStatus: null, Battery: 64, Source: BatterySource.UsbHid },
    "a valid Rainy75 HID frame confirms the keyboard is online");
var rainyMerged = PeripheralDiscovery.MergeUsbDevices(new Dictionary<string, Peripheral> { [rainyReceiverId] = rainySystem! },
    [new UsbDeviceReading(rainyReceiverId, rainyReported)]);
Expect(rainyMerged is [{ Battery: 64, ReceiverStatus: null }], "one online Rainy75 row replaces the receiver fallback when the first frame arrives");
var rainyReading = UsbBatteryReaders.ParseRainyBattery(rainyFrame)!.Value;
var frameAt = DateTimeOffset.UnixEpoch;
Expect(UsbBatteryReaders.StorePassiveReading(rainyReceiverId, rainyReading, frameAt), "the first Rainy75 frame requests an update");
Expect(!UsbBatteryReaders.StorePassiveReading(rainyReceiverId, rainyReading, frameAt.AddSeconds(30)),
    "a repeated fresh Rainy75 frame does not need a UI update");
Expect(UsbBatteryReaders.StorePassiveReading(rainyReceiverId, rainyReading, frameAt.AddSeconds(91)),
    "the same Rainy75 reading after cache expiry requests an immediate update");
Expect(PeripheralDiscovery.IsUsbPeripheralNode(Guid.Empty, rainyReceiverId) &&
    !PeripheralDiscovery.IsUsbPeripheralNode(Guid.Empty, @"USB\VID_36B0&PID_3075\TEST"),
    "Windows scans the known passive receiver root even before it has a HID child");

const string wiredA5Id = @"USB\VID_2023&PID_F019\WIRED";
var a5SystemFallback = new Dictionary<string, Peripheral>(StringComparer.OrdinalIgnoreCase)
{
    [wiredA5Id] = new Peripheral("MCHOSE A5 Pro Max", "USB", 72, PeripheralKind.Mouse) { Source = BatterySource.WindowsDevice },
};
var a5HidFailed = PeripheralDiscovery.MergeUsbDevices(a5SystemFallback,
    [new UsbDeviceReading(wiredA5Id, new Peripheral("MCHOSE A5 Pro Max", "USB", null, PeripheralKind.Mouse))]);
Expect(a5HidFailed.Count == 1 && a5HidFailed[0] is { Battery: 72, Source: BatterySource.WindowsDevice },
    "wired HID query failure falls back to Windows system battery without duplicates");
var a5HidSucceeded = PeripheralDiscovery.MergeUsbDevices(a5SystemFallback,
    [new UsbDeviceReading(wiredA5Id, new Peripheral("MCHOSE A5 Pro Max", "USB", 88, PeripheralKind.Mouse) { Source = BatterySource.UsbHid })]);
Expect(a5HidSucceeded.Count == 1 && a5HidSucceeded[0] is { Battery: 88, Source: BatterySource.UsbHid },
    "wired HID query success replaces Windows system entry without duplicates");

const string boltReceiverId = @"USB\VID_046D&PID_C548\BOLT";
var multiSlotMerged = PeripheralDiscovery.MergeUsbDevices(
    new Dictionary<string, Peripheral>(StringComparer.OrdinalIgnoreCase),
    [
        new UsbDeviceReading(boltReceiverId, new Peripheral("MX Master 3S", "Logi Bolt 接收器", 80, PeripheralKind.Mouse) { Source = BatterySource.UsbHid }),
        new UsbDeviceReading(boltReceiverId, new Peripheral("MX Keys S", "Logi Bolt 接收器", 55, PeripheralKind.Keyboard) { Source = BatterySource.UsbHid }),
    ]);
Expect(multiSlotMerged.Count == 2, "multi-slot receiver preserves all confirmed peripherals separately");

// T-018: System class, HID usage classification, composite order invariance, receiver labeling & online count
var mouse24g = PeripheralDiscovery.BuildUsbPeripheral(@"USB\VID_1234&PID_5678\M24G", "2.4G Wireless Mouse", null, [PeripheralKind.Mouse], 85);
Expect(mouse24g is { Name: "2.4G Wireless Mouse", Kind: PeripheralKind.Mouse, Battery: 85, ReceiverStatus: null },
    "2.4G Wireless Mouse with system battery is not skipped");
var receiverOnly = PeripheralDiscovery.BuildUsbPeripheral(@"USB\VID_1234&PID_5679\RCV", "2.4G Wireless", null, [], null);
Expect(receiverOnly is { Connection: "USB 接收器", ReceiverStatus: ReceiverLink.Unconfirmed, Battery: null },
    "receiver-only USB device is annotated as unconfirmed receiver");
var modelOnlyGamepadKind = PeripheralDiscovery.ClassifyUsbChild(Guid.Empty, [@"HID\VID_9999&PID_0001", "HID_DEVICE_UP:0001_U:0005"]);
Expect(modelOnlyGamepadKind == PeripheralKind.Gamepad, "model-number-only gamepad identified from standard HID usage");
var compositeOrderA = PeripheralDiscovery.ResolveCompositeKind([PeripheralKind.Mouse, PeripheralKind.Keyboard], "ACME Pro-9");
var compositeOrderB = PeripheralDiscovery.ResolveCompositeKind([PeripheralKind.Keyboard, PeripheralKind.Mouse], "ACME Pro-9");
Expect(compositeOrderA == compositeOrderB, "composite device classification is invariant to child enumeration order");
Expect(PeripheralDiscovery.ResolveCompositeKind([PeripheralKind.Mouse, PeripheralKind.Keyboard], "ACME Mechanical Keyboard") == PeripheralKind.Keyboard,
    "composite keyboard with mouse child resolves to Keyboard");
Expect(PeripheralDiscovery.ClassifyBluetoothDevice("Soundcore Speaker", ["Audio.Speaker"]) == PeripheralKind.Other,
    "Bluetooth Soundcore Speaker with Audio.Speaker category is not misclassified as Headphones");
Expect(PeripheralDiscovery.ClassifyBluetoothDevice("Soundcore Speaker", null) == PeripheralKind.Other,
    "Bluetooth Soundcore Speaker without category is not misclassified as Headphones");
Expect(PeripheralDiscovery.ClassifyBluetoothDevice("Model-X9", ["Audio.Headphone"]) == PeripheralKind.Headphones,
    "Bluetooth device with opaque model name uses system category first");

var mixedOnlineAndReceiver = new[]
{
    new Peripheral("MCHOSE A5", "USB 接收器", 89, PeripheralKind.Mouse),
    new Peripheral("Rainy75 V2", "USB", 100, PeripheralKind.Keyboard),
    new Peripheral("MCHOSE V9 PRO 接收器", "USB 接收器", null, PeripheralKind.Headphones) { ReceiverStatus = ReceiverLink.Unconfirmed },
};
Expect(TrayController.CountOnlinePeripherals(mixedOnlineAndReceiver) == 2 &&
    TrayController.FormatHeaderSubtitle(mixedOnlineAndReceiver, isRefreshing: false) == "2 台已连接",
    "online peripheral count excludes unconfirmed receivers");
Expect(TrayController.FormatHeaderSubtitle([mixedOnlineAndReceiver[2]], isRefreshing: false) == "仅检测到接收器" &&
    TrayController.FormatTrayTooltip([mixedOnlineAndReceiver[2]]) == "无线设备 — 仅检测到接收器",
    "receiver-only state reports receiver detection instead of online count");

var screenWorkArea = new System.Drawing.Rectangle(0, 0, 1920, 1040);
var menuSize = new System.Drawing.Size(340, 260);
var bottomTrayPos = TrayController.CalculateMenuPosition(new System.Drawing.Point(1860, 1060), menuSize, screenWorkArea, 96);
Expect(bottomTrayPos.X == 1920 - 340 - 8 && bottomTrayPos.Y == 1040 - 260 - 8,
    "bottom-right tray menu clamps cleanly inside working area above taskbar");
var topTrayPos = TrayController.CalculateMenuPosition(new System.Drawing.Point(400, 20), menuSize, new System.Drawing.Rectangle(0, 40, 1920, 1040), 96);
Expect(topTrayPos.X == 400 - 170 && topTrayPos.Y == 48,
    "top taskbar menu opens cleanly below taskbar centered on anchor");

using (var liveMenu = new FluentContextMenu
{
    Renderer = new DeviceMenuRenderer(),
    ShowImageMargin = false,
    ShowCheckMargin = false,
})
{
    var refreshBtn = new ActionMenuItem("立即刷新", "\uE72C");
    var exitBtn = new ActionMenuItem("退出", "\uE7E8");
    System.Windows.Forms.ToolStripItem? lastClicked = null;
    liveMenu.ItemClicked += (_, e) => lastClicked = e.ClickedItem;
    liveMenu.Closing += (_, e) =>
    {
        var clicked = lastClicked;
        lastClicked = null;
        if (e.CloseReason == System.Windows.Forms.ToolStripDropDownCloseReason.ItemClicked && clicked == refreshBtn)
            e.Cancel = true;
    };
    liveMenu.Items.Add(refreshBtn);
    liveMenu.Items.Add(exitBtn);
    liveMenu.Show(new System.Drawing.Point(100, 100));
    lastClicked = refreshBtn;
    liveMenu.Close(System.Windows.Forms.ToolStripDropDownCloseReason.ItemClicked);
    Expect(liveMenu.Visible, "clicking immediate refresh keeps tray menu open");
    lastClicked = exitBtn;
    liveMenu.Close(System.Windows.Forms.ToolStripDropDownCloseReason.ItemClicked);
    Expect(!liveMenu.Visible, "clicking exit still closes tray menu");
}

// Hover summary popup sizing, positioning, state transitions, and rendering
var bottomIcon = new System.Drawing.Point(1880, 1060);
var hoverEmptySize = TrayHoverPopup.CalculateBounds(bottomIcon, [], screenWorkArea, 96).Size;
var hoverOneSize = TrayHoverPopup.CalculateBounds(bottomIcon, [mixedOnlineAndReceiver[0]], screenWorkArea, 96).Size;
var hoverThreeBounds = TrayHoverPopup.CalculateBounds(bottomIcon, mixedOnlineAndReceiver, screenWorkArea, 96);
var hoverThreeSize = hoverThreeBounds.Size;
Expect(hoverEmptySize.Width >= 132 && hoverEmptySize.Height == 36, "empty hover popup uses compact single-line size");
Expect(hoverOneSize.Width >= 124 && hoverThreeSize.Height > hoverOneSize.Height,
    "hover popup grows vertically to display all connected devices");
Expect(TrayHoverPopup.FormatBatteryLabel(mixedOnlineAndReceiver[0]) == "89%" &&
    TrayHoverPopup.FormatBatteryLabel(mixedOnlineAndReceiver[2]) == "电量未知",
    "hover popup formats concise battery labels");

Expect(hoverThreeBounds.Right == 1920 - 8 && hoverThreeBounds.Bottom == 1040 - 8,
    "bottom taskbar hover popup clamps inside working area above taskbar");
var hoverOverflowBounds = TrayHoverPopup.CalculateBounds(new System.Drawing.Point(1600, 960), mixedOnlineAndReceiver, screenWorkArea, 96);
Expect(hoverOverflowBounds.Bottom == 960 - 18,
    "overflow flyout hover popup leaves clearance above cursor");

var highDpiWorkArea = new System.Drawing.Rectangle(-1366, 0, 1366, 720);
var manyHoverDevices = Enumerable.Repeat(mixedOnlineAndReceiver[0], 16).ToArray();
var highDpiHoverBounds = TrayHoverPopup.CalculateBounds(new System.Drawing.Point(-50, 740), manyHoverDevices, highDpiWorkArea, 144);
Expect(highDpiWorkArea.Contains(highDpiHoverBounds) &&
    TrayHoverPopup.CalculateVisibleDeviceCount(manyHoverDevices.Length, highDpiHoverBounds.Height, 144) == 13,
    "the 150% DPI hover popup fits its monitor and reserves a line for hidden devices");
var highDpiOverflowIcon = new System.Drawing.Point(-50, 620);
var highDpiOverflowBounds = TrayHoverPopup.CalculateBounds(highDpiOverflowIcon, manyHoverDevices, highDpiWorkArea, 144);
Expect(highDpiWorkArea.Contains(highDpiOverflowBounds) && highDpiOverflowBounds.Bottom <= highDpiOverflowIcon.Y - 27,
    "a tall popup does not cover the tray icon inside the overflow flyout");

var footerDevices = Enumerable.Repeat(mixedOnlineAndReceiver[0], 40).ToArray();
var footer96 = TrayHoverPopup.CalculateBounds(new System.Drawing.Point(1300, 740), footerDevices, new System.Drawing.Rectangle(0, 0, 1366, 720), 96);
var footer192 = TrayHoverPopup.CalculateBounds(new System.Drawing.Point(2600, 1480), footerDevices, new System.Drawing.Rectangle(0, 0, 2732, 1440), 192);
Expect(footer192.Width >= footer96.Width * 1.9, "hover footer text scales with the target monitor even when system DPI stays fixed");

var hoverOrigin = new System.Drawing.Point(1850, 1060);
long? leaveTick = null;
Expect(TrayController.EvaluateHoverState(false, hoverOrigin, hoverOrigin, 1000, 1100, ref leaveTick) == TrayController.HoverDecision.KeepWaiting,
    "hover waits before show delay elapses");
Expect(TrayController.EvaluateHoverState(false, hoverOrigin, hoverOrigin, 1000, 1200, ref leaveTick) == TrayController.HoverDecision.Show,
    "hover shows once cursor stays on tray icon for show delay");
Expect(TrayController.EvaluateHoverState(true, hoverOrigin, hoverOrigin, 1000, 5000, ref leaveTick) == TrayController.HoverDecision.KeepVisible,
    "hover stays visible while cursor remains stationary on tray icon");
var nearIcon = new System.Drawing.Point(1856, 1060);
Expect(TrayController.EvaluateHoverState(true, nearIcon, hoverOrigin, 1000, 5100, ref leaveTick) == TrayController.HoverDecision.KeepVisible,
    "hover keeps the leave grace period when the cursor departs after a long dwell");
Expect(TrayController.EvaluateHoverState(true, nearIcon, hoverOrigin, 1000, 5189, ref leaveTick) == TrayController.HoverDecision.KeepVisible &&
    TrayController.EvaluateHoverState(true, nearIcon, hoverOrigin, 1000, 5190, ref leaveTick) == TrayController.HoverDecision.Hide,
    "hover hides when the grace period expires");
leaveTick = null;
Expect(TrayController.EvaluateHoverState(false, new System.Drawing.Point(1920, 1060), hoverOrigin, 1000, 1050, ref leaveTick) == TrayController.HoverDecision.Hide,
    "hover cancels before showing when cursor sweeps past tray icon");
leaveTick = null;
Expect(TrayController.EvaluateHoverState(false, nearIcon, hoverOrigin, 1000, 1200, ref leaveTick) == TrayController.HoverDecision.KeepWaiting &&
    TrayController.EvaluateHoverState(false, nearIcon, hoverOrigin, 1000, 1289, ref leaveTick) == TrayController.HoverDecision.KeepWaiting &&
    TrayController.EvaluateHoverState(false, nearIcon, hoverOrigin, 1000, 1290, ref leaveTick) == TrayController.HoverDecision.Hide,
    "minor movement before the hover delay neither pops prematurely nor resets before grace expires, then cancels cleanly");

using (var populatedHover = new TrayHoverPopup())
{
    var workArea = System.Windows.Forms.Screen.FromPoint(System.Drawing.Point.Empty).WorkingArea;
    var anchor = new System.Drawing.Point(workArea.Right - 1, workArea.Bottom - 1);
    var manyDevices = Enumerable.Repeat(mixedOnlineAndReceiver[0], workArea.Height / 30 + 8).ToArray();
    populatedHover.ShowAt(anchor, manyDevices);
    Expect(workArea.Contains(populatedHover.Bounds), "live hover popup remains entirely within the work area with many devices");
}

using (var hoverCanvas = new System.Drawing.Bitmap(hoverThreeSize.Width, hoverThreeSize.Height))
using (var hg = System.Drawing.Graphics.FromImage(hoverCanvas))
{
    TrayHoverPopup.RenderContent(hg, hoverThreeSize, mixedOnlineAndReceiver, palette, 96);
}
using (var emptyHoverCanvas = new System.Drawing.Bitmap(hoverEmptySize.Width, hoverEmptySize.Height))
using (var ehg = System.Drawing.Graphics.FromImage(emptyHoverCanvas))
{
    TrayHoverPopup.RenderContent(ehg, hoverEmptySize, [], palette, 96);
}

// T-022: Logitech SoftwareId rotation isolates delayed IRoot.GetFeature replies
int swCounter = 0;
var swSequence = Enumerable.Range(0, 16).Select(_ => LogitechHidppReader.NextSoftwareId(ref swCounter)).ToArray();
Expect(swSequence[0] == 1 && swSequence[14] == 15 && swSequence[15] == 1 && swSequence.All(id => id is >= 1 and <= 15),
    "Logitech HID++ 2.0 SoftwareId rotates cleanly across 1..15 without ever using 0");

var delayedLogiTransport = new DelayedFeatureLogitechTransport(validLogiCollection, respondToSlot: 1, batteryPercent: 63, deviceName: "MX Vertical");
var delayedLogiReadings = LogitechHidppReader.ReadDeviceAsync(
    @"USB\VID_046D&PID_C548\DELAYED", "Logi Bolt Receiver", ["hid://logi-delayed"],
    delayedLogiTransport, CancellationToken.None,
    slotCache: new ConcurrentDictionary<string, LogitechHidppReader.CachedSlot>()).GetAwaiter().GetResult();
Expect(delayedLogiReadings is [{ Peripheral: { Name: "MX Vertical", Battery: 63, Source: BatterySource.UsbHid } }] &&
    delayedLogiTransport.DelayedReplyInjected &&
    delayedLogiTransport.QueriedBatteryFeatureIndex == 0x05,
    "Logitech ignores delayed 0x1004 reply with stale SoftwareId and reads fallback 0x1000 feature index");

// T-006: ATK / VXE / VGN (Compx 17-byte protocol) strict whitelist, zero-write checks & packet parsing
var compxRequest = CompxMouseReader.BuildBatteryRequest();
Expect(compxRequest.Length == 17 && compxRequest[0] == 0x08 && compxRequest[1] == 0x04 &&
    compxRequest[16] == 0x49 && CompxMouseReader.VerifyChecksum(compxRequest),
    "Compx battery request matches 08 04 ... 49 with 0x55 checksum");

var compxReply = new byte[17];
compxReply[0] = 0x08;
compxReply[1] = 0x04;
compxReply[5] = 0x01;
compxReply[6] = 84;
compxReply[7] = 0;
compxReply[8] = 0x0F;
compxReply[9] = 0xA0; // 4000 mV
compxReply[16] = CompxMouseReader.ComputeChecksum(compxReply.AsSpan(0, 16));
Expect(CompxMouseReader.ParseBatteryResponse(compxReply) is { Online: true, Percent: 84, Charging: false },
    "Compx normal wireless battery response");
compxReply[7] = 1;
compxReply[16] = CompxMouseReader.ComputeChecksum(compxReply.AsSpan(0, 16));
Expect(CompxMouseReader.ParseBatteryResponse(compxReply) is { Online: true, Percent: 84, Charging: true },
    "Compx wired/charging battery response");
compxReply[16] ^= 0x01;
Expect(CompxMouseReader.ParseBatteryResponse(compxReply) is null, "Compx rejects corrupted checksum");

var compxOffline = new byte[17];
compxOffline[0] = 0x08;
compxOffline[1] = 0x04;
compxOffline[16] = CompxMouseReader.ComputeChecksum(compxOffline.AsSpan(0, 16));
Expect(CompxMouseReader.ParseBatteryResponse(compxOffline) is { Online: false, Percent: null },
    "Compx treats 0% + 0mV as sleeping/offline");

var validCompxCollection = new HidTransport.HidCollectionInfo(0xFF02, 0x0002, 17, 17, 0, [0x08], [0x08], []);
var wrongCompxCollection = new HidTransport.HidCollectionInfo(0x0001, 0x0002, 17, 17, 0, [0x08], [0x08], []);
var compxUnknownTransport = new MockCompxTransport(validCompxCollection, 77);
var compxUnknown = CompxMouseReader.ReadDeviceAsync(@"USB\VID_3554&PID_9999\TEST", "Unknown Compx", ["hid://compx-unknown"],
    compxUnknownTransport, CancellationToken.None).GetAwaiter().GetResult();
Expect(compxUnknown is null && compxUnknownTransport.OpenCount == 0 && compxUnknownTransport.WriteCount == 0,
    "unknown Compx/VXE PID performs zero opens and zero writes");

var compxBadCapsTransport = new MockCompxTransport(validCompxCollection, 77) { CollectionOverride = wrongCompxCollection };
var compxBadCaps = CompxMouseReader.ReadDeviceAsync(@"USB\VID_3554&PID_F58E\TEST", "VXE R1 SE+", ["hid://compx-badcaps"],
    compxBadCapsTransport, CancellationToken.None).GetAwaiter().GetResult();
Expect(compxBadCaps is null && compxBadCapsTransport.OpenCount == 0 && compxBadCapsTransport.WriteCount == 0,
    "whitelisted Compx mouse with mismatched HID collection performs zero writes");

var compxValidTransport = new MockCompxTransport(validCompxCollection, 77);
var compxValid = CompxMouseReader.ReadDeviceAsync(@"USB\VID_3554&PID_F58E\TEST", "VXE R1 SE+", ["hid://compx-valid"],
    compxValidTransport, CancellationToken.None).GetAwaiter().GetResult();
Expect(compxValid is { Peripheral: { Name: "VXE R1 SE+", Connection: "USB 接收器", Battery: 77, Kind: PeripheralKind.Mouse, Source: BatterySource.UsbHid } },
    "whitelisted VXE R1 SE+ reads battery through Compx vendor HID channel");

// T-006: HyperX Cloud Alpha Wireless strict whitelist, zero-write checks & packet parsing
var hyperxReq = HyperXHeadsetReader.BuildBatteryRequest(52);
Expect(hyperxReq.Length == 52 && hyperxReq[0] == 0x21 && hyperxReq[1] == 0xBB && hyperxReq[2] == 0x0B,
    "HyperX Cloud Alpha Wireless battery request starts with 21 BB 0B");
Expect(HyperXHeadsetReader.ParseBatteryResponse([0x21, 0xBB, 0x0B, 68, 0x00]) is { Online: true, Percent: 68 },
    "HyperX Cloud Alpha Wireless parses valid battery percentage");
Expect(HyperXHeadsetReader.ParseBatteryResponse([0x21, 0xBB, 0x0B, 0, 0x00]) is { Online: false, Percent: null },
    "HyperX Cloud Alpha Wireless parses 0% as headset offline");
Expect(HyperXHeadsetReader.ParseBatteryResponse([0x21, 0xBB, 0x0C, 68, 0x00]) is null &&
    HyperXHeadsetReader.ParseBatteryResponse([0x21, 0xBB, 0x0B, 101, 0x00]) is null,
    "HyperX rejects unrelated sub-command and out-of-range percentage");

var validHyperxCollection = new HidTransport.HidCollectionInfo(0xFF43, 0x0202, 52, 52, 0, [0x21], [0x21], []);
var wrongHyperxCollection = new HidTransport.HidCollectionInfo(0xFF00, 0x0001, 52, 52, 0, [0x21], [0x21], []);
var hyperxUnknownTransport = new MockHyperXTransport(validHyperxCollection, 68);
var hyperxUnknown = HyperXHeadsetReader.ReadDeviceAsync(@"USB\VID_03F0&PID_9999\TEST", "HP Printer", ["hid://hp-unknown"],
    hyperxUnknownTransport, CancellationToken.None).GetAwaiter().GetResult();
Expect(hyperxUnknown is null && hyperxUnknownTransport.OpenCount == 0 && hyperxUnknownTransport.WriteCount == 0,
    "unknown HP/HyperX VID_03F0 PID performs zero opens and zero writes");

var hyperxBadCapsTransport = new MockHyperXTransport(wrongHyperxCollection, 68);
var hyperxBadCaps = HyperXHeadsetReader.ReadDeviceAsync(@"USB\VID_03F0&PID_098D\TEST", "HyperX Cloud Alpha Wireless", ["hid://hx-badcaps"],
    hyperxBadCapsTransport, CancellationToken.None).GetAwaiter().GetResult();
Expect(hyperxBadCaps is null && hyperxBadCapsTransport.OpenCount == 0 && hyperxBadCapsTransport.WriteCount == 0,
    "HyperX with mismatched HID collection performs zero writes");

var hyperxValidTransport = new MockHyperXTransport(validHyperxCollection, 68);
var hyperxValid = HyperXHeadsetReader.ReadDeviceAsync(@"USB\VID_03F0&PID_098D\TEST", "HyperX Cloud Alpha Wireless", ["hid://hx-valid"],
    hyperxValidTransport, CancellationToken.None).GetAwaiter().GetResult();
Expect(hyperxValid is { Peripheral: { Name: "HyperX Cloud Alpha Wireless", Battery: 68, Kind: PeripheralKind.Headphones, Source: BatterySource.UsbHid } },
    "HyperX Cloud Alpha Wireless reads battery via vendor HID channel");

var hyperxOfflineTransport = new MockHyperXTransport(validHyperxCollection, 0);
var hyperxOffline = HyperXHeadsetReader.ReadDeviceAsync(@"USB\VID_03F0&PID_098D\TEST", "HyperX Cloud Alpha Wireless", ["hid://hx-offline"],
    hyperxOfflineTransport, CancellationToken.None).GetAwaiter().GetResult();
Expect(hyperxOffline is { Peripheral: { ReceiverStatus: ReceiverLink.Offline, Battery: null } },
    "HyperX Cloud Alpha Wireless reports offline receiver state when headset is off");

// Bilingual UI localization checks (ZH vs EN)
Expect(AppStrings.IsChineseCulture(CultureInfo.GetCultureInfo("zh-CN")) &&
    AppStrings.IsChineseCulture(CultureInfo.GetCultureInfo("zh-TW")) &&
    !AppStrings.IsChineseCulture(CultureInfo.GetCultureInfo("en-US")),
    "UI language detection distinguishes Chinese and English cultures");
try
{
    AppStrings.OverrideChinese = false;
    var enMouse = new Peripheral("MCHOSE A5", "USB 接收器", 85, PeripheralKind.Mouse) { Source = BatterySource.UsbHid };
    var enOffline = new Peripheral("MCHOSE V9 PRO 接收器", "USB 接收器", null, PeripheralKind.Headphones) { ReceiverStatus = ReceiverLink.Offline };
    Expect(AppStrings.AppTitle == "Peripheral Battery" &&
        AppStrings.ActionRefresh == "Refresh now" &&
        AppStrings.ActionCheckUpdates == "Check for updates" &&
        AppStrings.ActionCopyDiagnostics == "Copy diagnostics" &&
        enMouse.BatteryText == "85%" &&
        enOffline.BatteryText == "Headset offline" &&
        AppStrings.FormatDeviceSubtitle(enMouse.Connection, null) == "USB Receiver" &&
        AppStrings.FormatDeviceSubtitle(enOffline.Connection, enOffline.ReceiverStatus) == "USB Receiver · Offline" &&
        TrayController.FormatHeaderSubtitle([enMouse, enOffline], isRefreshing: false) == "1 connected" &&
        TrayController.FormatTrayTooltip([enOffline]) == "Wireless Devices — Receiver only",
        "English UI localization formats titles, actions, statuses, and subtitles cleanly");
}
finally
{
    AppStrings.OverrideChinese = true;
}

// Second-instance activation event & anchor checks
string testEventName = $@"Local\WirelessDeviceManagement.TestActivate.{Guid.NewGuid():N}";
using (var waitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, testEventName))
{
    Expect(WirelessDeviceManagement.Program.SignalRunningInstance(testEventName) && waitEvent.WaitOne(100),
        "second-instance signal wakes the existing instance activation event");
}
var activationAnchor = TrayController.CalculateActivationAnchor(screenWorkArea, 96);
Expect(activationAnchor.X < screenWorkArea.Right && activationAnchor.Y > screenWorkArea.Bottom,
    "second-instance activation anchor opens cleanly above bottom-right taskbar notification area");

// Sanitized diagnostic exporter checks (strict privacy redaction)
Expect(DiagnosticExporter.SanitizeHardwareId(@"\\?\hid#vid_2023&pid_f013&mi_01#8&deadbeef&0&0000#{4d1e55b2}") == "VID_2023&PID_F013",
    "diagnostic sanitizer keeps only VID/PID and strips serial/instance tail");
Expect(DiagnosticExporter.SanitizeHardwareId(@"BTHENUM\DEV_AABBCCDDEEFF\7&123456") == "Redacted",
    "diagnostic sanitizer completely redacts Bluetooth MAC addresses");
var diagReport = DiagnosticExporter.BuildReport(
    mixedOnlineAndReceiver,
    [new DiagnosticExporter.SanitizedHidEntry("VID_2023&PID_F013", "MCHOSE A5", 0xFFFF, 0x0001, 65, 65, 65, "Feat:0x00")],
    "1.1.0", "Microsoft Windows 11", "X64", "zh-CN");
Expect(diagReport.Contains("VID_2023&PID_F013", StringComparison.Ordinal) &&
    diagReport.Contains("MCHOSE A5", StringComparison.Ordinal) &&
    !diagReport.Contains("AABBCCDDEEFF", StringComparison.Ordinal) &&
    !diagReport.Contains(@"C:\Users", StringComparison.OrdinalIgnoreCase),
    "sanitized diagnostic Markdown includes device & HID signatures without sensitive data");

// Manual update checker SemVer & URL safety checks
Expect(UpdateChecker.TryParseVersion("v1.2.3", out var parsedVer) && parsedVer == new Version(1, 2, 3),
    "update checker parses v-prefixed SemVer tags");
Expect(UpdateChecker.TryParseVersion("v2.0.0-beta.1", out var betaVer) && betaVer == new Version(2, 0, 0),
    "update checker strips prerelease suffix cleanly");
Expect(!UpdateChecker.TryParseVersion("not-a-version", out _), "update checker rejects invalid version tags");
Expect(UpdateChecker.IsSafeReleaseUrl("https://github.com/LINOO-CH/WirelessDeviceManagement/releases/tag/v1.1.0") &&
    !UpdateChecker.IsSafeReleaseUrl("https://evil.example.com/releases/tag/v1.1.0") &&
    !UpdateChecker.IsSafeReleaseUrl("http://github.com/LINOO-CH/WirelessDeviceManagement/releases/tag/v1.1.0"),
    "update checker restricts external launch URLs strictly to HTTPS repository releases");
Expect(UpdateChecker.CompareRelease(new Version(1, 0, 0), "v1.1.0", "https://github.com/LINOO-CH/WirelessDeviceManagement/releases/tag/v1.1.0").Status == UpdateChecker.UpdateStatus.UpdateAvailable &&
    UpdateChecker.CompareRelease(new Version(1, 1, 0), "v1.1.0", null).Status == UpdateChecker.UpdateStatus.UpToDate &&
    UpdateChecker.CompareRelease(new Version(1, 1, 0), "invalid", null).Status == UpdateChecker.UpdateStatus.Failed,
    "update checker compares current vs latest release versions accurately");

AppStrings.OverrideChinese = null;
Console.WriteLine("Receiver identity, battery reports, HID++ 2.0, Razer, Sony, Compx, HyperX, localization, diagnostics, update check, tray icon, hover summary, and Fluent menu checks passed.");

static void Expect([DoesNotReturnIf(false)] bool condition, string description)
{
    if (!condition)
        throw new InvalidOperationException($"Failed: {description}");
}

sealed class MockLogitechTransport(
    HidTransport.HidCollectionInfo collection,
    byte respondToSlot = 0,
    byte batteryPercent = 0,
    bool charging = false,
    string deviceName = "",
    bool supportBatteryFeatures = true) : LogitechHidppReader.ILogitechTransport
{
    private readonly byte respondToSlot = respondToSlot;
    private readonly byte batteryPercent = batteryPercent;
    private readonly bool charging = charging;
    private readonly string deviceName = deviceName;
    private readonly bool supportBatteryFeatures = supportBatteryFeatures;

    public int FailOpenCount { get; set; }
    public int DropRepliesCount { get; set; }
    public int OpenCount { get; private set; }
    public int WriteCount { get; private set; }
    public bool SawPingBeforeBattery { get; private set; }
    public List<byte> WrittenIndices { get; } = [];
    private bool sawPing;

    public bool TryGetCollectionInfo(string path, out HidTransport.HidCollectionInfo info)
    {
        info = collection;
        return true;
    }

    public LogitechHidppReader.ILogitechSession? OpenSession(string path)
    {
        if (FailOpenCount > 0)
        {
            FailOpenCount--;
            return null;
        }
        OpenCount++;
        return new Session(this);
    }

    private sealed class Session(MockLogitechTransport owner) : LogitechHidppReader.ILogitechSession
    {
        private readonly Queue<byte[]> pendingReplies = new();

        public Task WriteAsync(byte[] report, CancellationToken token)
        {
            owner.WriteCount++;
            owner.WrittenIndices.Add(report[1]);

            if (owner.DropRepliesCount > 0)
            {
                owner.DropRepliesCount--;
                return Task.CompletedTask;
            }

            byte index = report[1];
            byte feature = report[2];
            byte fnSw = report[3];
            var reply = new byte[20];
            reply[0] = 0x11;
            reply[1] = index;

            if (index != owner.respondToSlot)
            {
                reply[2] = 0xFF;
                reply[3] = feature;
                reply[4] = fnSw;
                reply[5] = 0x05;
                pendingReplies.Enqueue(reply);
                return Task.CompletedTask;
            }

            if (feature == 0x00 && (fnSw >> 4) == 0x01)
            {
                owner.sawPing = true;
                reply[2] = 0x00;
                reply[3] = fnSw;
                reply[4] = 4; // HID++ 4.5
                reply[5] = 5;
                reply[6] = report[6];
            }
            else if (feature == 0x00 && (fnSw >> 4) == 0x00)
            {
                ushort featureId = (ushort)((report[4] << 8) | report[5]);
                reply[2] = 0x00;
                reply[3] = fnSw;
                reply[4] = featureId switch
                {
                    0x1004 when owner.supportBatteryFeatures => 0x05,
                    0x0005 => 0x06,
                    _ => 0x00,
                };
            }
            else if (feature == 0x05 && (fnSw >> 4) == 0x01)
            {
                owner.SawPingBeforeBattery = owner.sawPing;
                reply[2] = 0x05;
                reply[3] = fnSw;
                reply[4] = owner.batteryPercent;
                reply[5] = 0x04;
                reply[6] = owner.charging ? (byte)1 : (byte)0;
            }
            else if (feature == 0x06 && (fnSw >> 4) == 0x00)
            {
                reply[2] = 0x06;
                reply[3] = fnSw;
                reply[4] = (byte)System.Text.Encoding.UTF8.GetByteCount(owner.deviceName);
            }
            else if (feature == 0x06 && (fnSw >> 4) == 0x01)
            {
                var nameBytes = System.Text.Encoding.UTF8.GetBytes(owner.deviceName);
                int offset = report[4];
                int take = Math.Min(16, Math.Max(0, nameBytes.Length - offset));
                reply[2] = 0x06;
                reply[3] = fnSw;
                nameBytes.AsSpan(offset, take).CopyTo(reply.AsSpan(4));
            }
            else if (feature == 0x06 && (fnSw >> 4) == 0x02)
            {
                reply[2] = 0x06;
                reply[3] = fnSw;
                reply[4] = 3; // Mouse
            }

            pendingReplies.Enqueue(reply);
            return Task.CompletedTask;
        }

        public Task<int> ReadAsync(byte[] buffer, CancellationToken token)
        {
            if (pendingReplies.Count == 0)
                return Task.FromResult(0);
            var reply = pendingReplies.Dequeue();
            reply.CopyTo(buffer, 0);
            return Task.FromResult(reply.Length);
        }

        public void Dispose() { }
    }
}

sealed class MockRazerTransport(
    HidTransport.HidCollectionInfo collection,
    byte expectedTxId = 0x1F,
    byte rawBattery = 0,
    bool charging = false,
    bool forceNotSupported = false) : RazerReader.IRazerTransport
{
    private readonly byte expectedTxId = expectedTxId;
    private readonly byte rawBattery = rawBattery;
    private readonly bool charging = charging;
    private readonly bool forceNotSupported = forceNotSupported;

    public int FailOpenCount { get; set; }
    public int TimeoutRepliesCount { get; set; }
    public int OpenCount { get; private set; }
    public int WriteCount { get; private set; }
    public List<byte> WrittenTxIds { get; } = [];

    public bool TryGetCollectionInfo(string path, out HidTransport.HidCollectionInfo info)
    {
        info = collection;
        return true;
    }

    public RazerReader.IRazerFeatureSession? OpenSession(string path)
    {
        if (FailOpenCount > 0)
        {
            FailOpenCount--;
            return null;
        }
        OpenCount++;
        return new Session(this);
    }

    private sealed class Session(MockRazerTransport owner) : RazerReader.IRazerFeatureSession
    {
        private byte[]? nextReply;

        public bool SetFeature(byte[] buffer)
        {
            owner.WriteCount++;
            owner.WrittenTxIds.Add(buffer[2]);
            if (buffer[2] != owner.expectedTxId)
            {
                nextReply = null;
                return true;
            }

            var reply = RazerReader.BuildCommandReport(buffer[2], buffer[7], buffer[8]);
            if (owner.forceNotSupported)
            {
                reply[1] = 0x05; // StatusNotSupported
            }
            else if (owner.TimeoutRepliesCount > 0)
            {
                owner.TimeoutRepliesCount--;
                reply[1] = 0x04; // StatusTimeout
            }
            else
            {
                reply[1] = 0x02; // StatusSuccess
                reply[10] = buffer[8] switch
                {
                    0x80 => owner.rawBattery,
                    0x84 => owner.charging ? (byte)1 : (byte)0,
                    _ => 0,
                };
            }
            reply[89] = RazerReader.ComputeChecksum(reply);
            nextReply = reply;
            return true;
        }

        public bool GetFeature(byte[] buffer)
        {
            if (nextReply is null)
                return false;
            nextReply.CopyTo(buffer, 0);
            return true;
        }

        public void Dispose() { }
    }
}

sealed class DelayedFeatureLogitechTransport(
    HidTransport.HidCollectionInfo collection,
    byte respondToSlot,
    byte batteryPercent,
    string deviceName) : LogitechHidppReader.ILogitechTransport
{
    private readonly byte respondToSlot = respondToSlot;
    private readonly byte batteryPercent = batteryPercent;
    private readonly string deviceName = deviceName;

    public bool DelayedReplyInjected { get; private set; }
    public byte QueriedBatteryFeatureIndex { get; private set; }

    public bool TryGetCollectionInfo(string path, out HidTransport.HidCollectionInfo info)
    {
        info = collection;
        return true;
    }

    public LogitechHidppReader.ILogitechSession? OpenSession(string path) => new Session(this);

    private sealed class Session(DelayedFeatureLogitechTransport owner) : LogitechHidppReader.ILogitechSession
    {
        private readonly Queue<byte[]> pending = new();
        private byte[]? delayedStaleUnifiedReply;

        public Task WriteAsync(byte[] report, CancellationToken token)
        {
            byte index = report[1];
            byte feature = report[2];
            byte fnSw = report[3];
            var reply = new byte[20];
            reply[0] = 0x11;
            reply[1] = index;

            if (index != owner.respondToSlot)
            {
                reply[2] = 0xFF;
                reply[3] = feature;
                reply[4] = fnSw;
                reply[5] = 0x05;
                pending.Enqueue(reply);
                return Task.CompletedTask;
            }

            if (feature == 0x00 && (fnSw >> 4) == 0x01)
            {
                reply[2] = 0x00;
                reply[3] = fnSw;
                reply[4] = 4;
                reply[5] = 5;
                reply[6] = report[6];
                pending.Enqueue(reply);
            }
            else if (feature == 0x00 && (fnSw >> 4) == 0x00)
            {
                ushort featureId = (ushort)((report[4] << 8) | report[5]);
                if (featureId == 0x1004)
                {
                    // Simulate timeout on 0x1004 and stash its late reply to arrive during the 0x1000 fallback!
                    reply[2] = 0x00;
                    reply[3] = fnSw;
                    reply[4] = 0x09; // Stale wrong feature index
                    delayedStaleUnifiedReply = reply;
                    return Task.CompletedTask;
                }

                if (featureId == 0x1000 && delayedStaleUnifiedReply is not null)
                {
                    owner.DelayedReplyInjected = true;
                    pending.Enqueue(delayedStaleUnifiedReply);
                    delayedStaleUnifiedReply = null;
                }

                reply[2] = 0x00;
                reply[3] = fnSw;
                reply[4] = featureId switch
                {
                    0x1000 => 0x05,
                    0x0005 => 0x06,
                    _ => 0x00,
                };
                pending.Enqueue(reply);
            }
            else if (feature == 0x05 && (fnSw >> 4) == 0x00)
            {
                owner.QueriedBatteryFeatureIndex = feature;
                reply[2] = 0x05;
                reply[3] = fnSw;
                reply[4] = owner.batteryPercent;
                reply[5] = 50;
                reply[6] = 0;
                pending.Enqueue(reply);
            }
            else if (feature == 0x06 && (fnSw >> 4) == 0x00)
            {
                reply[2] = 0x06;
                reply[3] = fnSw;
                reply[4] = (byte)System.Text.Encoding.UTF8.GetByteCount(owner.deviceName);
                pending.Enqueue(reply);
            }
            else if (feature == 0x06 && (fnSw >> 4) == 0x01)
            {
                var nameBytes = System.Text.Encoding.UTF8.GetBytes(owner.deviceName);
                int offset = report[4];
                int take = Math.Min(16, Math.Max(0, nameBytes.Length - offset));
                reply[2] = 0x06;
                reply[3] = fnSw;
                nameBytes.AsSpan(offset, take).CopyTo(reply.AsSpan(4));
                pending.Enqueue(reply);
            }
            else if (feature == 0x06 && (fnSw >> 4) == 0x02)
            {
                reply[2] = 0x06;
                reply[3] = fnSw;
                reply[4] = 3;
                pending.Enqueue(reply);
            }

            return Task.CompletedTask;
        }

        public Task<int> ReadAsync(byte[] buffer, CancellationToken token)
        {
            if (pending.Count == 0)
                return Task.FromResult(0);
            var next = pending.Dequeue();
            next.CopyTo(buffer, 0);
            return Task.FromResult(next.Length);
        }

        public void Dispose() { }
    }
}

sealed class MockCompxTransport(HidTransport.HidCollectionInfo collection, byte batteryPercent) : CompxMouseReader.ICompxTransport
{
    public HidTransport.HidCollectionInfo? CollectionOverride { get; set; }
    public int OpenCount { get; private set; }
    public int WriteCount { get; private set; }

    public bool TryGetCollectionInfo(string path, out HidTransport.HidCollectionInfo info)
    {
        info = CollectionOverride ?? collection;
        return true;
    }

    public CompxMouseReader.ICompxSession? OpenSession(string path)
    {
        OpenCount++;
        return new Session(this, batteryPercent);
    }

    private sealed class Session(MockCompxTransport owner, byte percent) : CompxMouseReader.ICompxSession
    {
        private byte[]? pending;

        public Task WriteAsync(byte[] report, CancellationToken token)
        {
            owner.WriteCount++;
            var reply = new byte[17];
            reply[0] = 0x08;
            reply[1] = 0x04;
            reply[5] = 0x01;
            reply[6] = percent;
            reply[7] = 0;
            reply[8] = 0x0F;
            reply[9] = 0xA0;
            reply[16] = CompxMouseReader.ComputeChecksum(reply.AsSpan(0, 16));
            pending = reply;
            return Task.CompletedTask;
        }

        public Task<int> ReadAsync(byte[] buffer, CancellationToken token)
        {
            if (pending is null)
                return Task.FromResult(0);
            pending.CopyTo(buffer, 0);
            int len = pending.Length;
            pending = null;
            return Task.FromResult(len);
        }

        public void Dispose() { }
    }
}

sealed class MockHyperXTransport(HidTransport.HidCollectionInfo collection, byte batteryPercent) : HyperXHeadsetReader.IHyperXTransport
{
    public int OpenCount { get; private set; }
    public int WriteCount { get; private set; }

    public bool TryGetCollectionInfo(string path, out HidTransport.HidCollectionInfo info)
    {
        info = collection;
        return true;
    }

    public HyperXHeadsetReader.IHyperXSession? OpenSession(string path, int inputLength)
    {
        OpenCount++;
        return new Session(this, batteryPercent, inputLength);
    }

    private sealed class Session(MockHyperXTransport owner, byte percent, int inputLength) : HyperXHeadsetReader.IHyperXSession
    {
        private byte[]? pending;

        public Task WriteAsync(byte[] report, CancellationToken token)
        {
            owner.WriteCount++;
            var reply = new byte[Math.Max(20, inputLength)];
            reply[0] = 0x21;
            reply[1] = 0xBB;
            reply[2] = 0x0B;
            reply[3] = percent;
            pending = reply;
            return Task.CompletedTask;
        }

        public Task<int> ReadAsync(byte[] buffer, CancellationToken token)
        {
            if (pending is null)
                return Task.FromResult(0);
            int len = Math.Min(buffer.Length, pending.Length);
            pending.AsSpan(0, len).CopyTo(buffer);
            pending = null;
            return Task.FromResult(len);
        }

        public void Dispose() { }
    }
}
