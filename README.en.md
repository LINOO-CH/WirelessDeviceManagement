# Wireless Device Management

<p align="center">
  <a href="README.md">简体中文</a> · <b>English</b>
</p>

A lightweight, zero-dependency **Windows system tray utility** for monitoring the battery level and connection status of wired and wireless peripherals (mice, keyboards, headsets, and gamepads) at a glance.

<p align="center">
  <img src="assets/preview.png" alt="Wireless Device Management tray panel preview" width="340" />
</p>

## Highlights

- **Portable single-file executable**: Download the `.exe` and run directly — no installer, no background service, no kernel drivers, and no heavy vendor suites (G HUB / Synapse) required.
- **Native Windows 11 Fluent UI**: Automatically adapts to Windows Light, Dark, and High Contrast themes with native Windows 11 rounded corners and crisp high-DPI vector battery icons.
- **Quiet and reliable**: Preloads on startup, refreshes on device plug/unplug events (250 ms debounce), and polls silently every 15 seconds without intrusive popup notifications.
- **Strict zero-blind-write safety**: Private USB HID queries are restricted to verified allowlists, HID collection signatures, and firmware gates. Unknown models are never written to and safely fall back to Windows standard properties or Bluetooth battery services.

---

## Quick Start (User Guide)

### 1. Requirements

- **OS**: Windows 10 (version 2004 / build 19041 or later); **Windows 11** recommended.
- **Runtime**: Release binaries are self-contained single files — **no separate .NET installation needed**.

### 2. Download

Download the matching executable from the **[Releases](https://github.com/LINOO-CH/WirelessDeviceManagement/releases)** page (or the latest build artifact in [Actions](https://github.com/LINOO-CH/WirelessDeviceManagement/actions)):

| File | Target Architecture |
| :--- | :--- |
| `WirelessDeviceManagement-win-x64.exe` | **Most Windows PCs** (Intel / AMD 64-bit) |
| `WirelessDeviceManagement-win-arm64.exe` | Windows ARM64 devices (Snapdragon laptops, Surface Pro X, etc.) |

> 💡 **Tip**: Place the `.exe` in a permanent folder (e.g., `C:\Tools\WirelessDeviceManagement\`) before enabling launch-at-login.

### 3. First Launch & Windows SmartScreen

Double-click `WirelessDeviceManagement-win-x64.exe`. A battery icon will appear in the **system tray notification area** at the bottom-right corner of the taskbar (click the `^` overflow chevron if hidden, and drag the icon onto the taskbar to keep it pinned).

> ⚠️ **Seeing "Windows protected your PC" (SmartScreen)?**  
> Because this is a free, community open-source project without a paid commercial code-signing certificate, Windows SmartScreen may show a warning on first launch:
> 1. Click **"More info"** → **"Run anyway"** to launch normally.
> 2. If you prefer, you can inspect the full source code in this repository and build the executable yourself using the instructions below.

### 4. Everyday Usage & Status Indicators

- **Open the panel**: **Left-click or right-click** the tray icon — both open the panel cleanly at the exact same position above the taskbar icon.
- **Battery colors**:
  - 🟢 **Green** (`> 50%`): Good battery
  - 🟠 **Amber** (`21% – 50%`): Medium / low battery
  - 🔴 **Red** (`≤ 20%`): Low battery (the taskbar tray icon also turns red)
  - ⚪ **Gray hollow battery (Unknown)**: No battery reading is exposed over the current connection
- **Header count & tooltips**:
  - The header count only counts **confirmed online peripherals** — plugged-in wireless receivers with unconfirmed or offline devices are excluded.
  - **Hover over the tray icon** for a compact summary; **hover over any device row** to view its connection type, reading source (Windows Device Property / Bluetooth HFP / BLE GATT / USB HID), or the exact reason a receiver could not report battery (such as outdated receiver firmware).
- **Refresh in place**: Clicking **Refresh** keeps the panel open and updates device readings live without dismissing the menu.
- **Launch at startup**: Toggle the startup option in the menu (off by default, stored in the current user registry). If you move the `.exe` later, the startup path updates automatically on the next run.
- **Uninstall**: Uncheck launch at startup → click Exit → delete the `.exe`. Nothing is left behind.

---

## Device Compatibility

Device detection, online confirmation, and battery reporting depend on the hardware model, firmware version, and connection mode (Bluetooth vs. 2.4 GHz dongle vs. wired USB).

> 📢 **Transparency note**: The author does not own every peripheral on the market. Models marked **"Pending real-device feedback"** are implemented from established open specifications (Linux kernel, Solaar, OpenRazer, and public HID specs) and verified with simulated packet unit tests. Real-world feedback via GitHub Issues is warmly welcomed!

| Device / Protocol | Connection & Identifier | Capabilities | Verification Status |
| :--- | :--- | :--- | :--- |
| **Classic Bluetooth headsets / peripherals** | Windows standard property + HFP | Percentage battery | ✅ Hardware-verified (MCHOSE V9 Pro Bluetooth) |
| **Bluetooth LE peripherals** | Windows property + GATT Battery Service (`0x180F`) | Percentage battery (when exposed by device) | 🧪 Generic protocol implemented; depends on device |
| **Xbox Wireless Controller** | Bluetooth `045E:02E0 / 02FD / 0B05 / 0B13 / 0B22` | Windows Gaming Input battery levels with unreported-battery fallback protection | ✅ Verified on `02E0`; other PIDs pending feedback |
| **WOBKEY Rainy75 V2** | USB wired `36B0:3075` / 2.4G dongle `36B0:3071` | Read-only background passive HID listener (0 ms polling block) | ✅ Wired `3075` verified; dongle `3071` pending feedback |
| **MCHOSE A5 Series Mice** | 2.4G dongle `2023:F013` / A5 Pro Max wired `2023:F019` | Dedicated USB HID battery query; wired falls back to Windows battery if HID fails | ✅ Dongle `F013` verified; wired `F019` pending feedback |
| **MCHOSE V9 Pro / G9 Pro Receivers** | `291D:385D` (product-name & firmware gated) | V9 Pro FW `≥ 0008` / G9 Pro FW `≥ 0006` battery & offline status; older FW explains limitation | ✅ FW `0004` fallback verified; newer FW pending feedback |
| **MCHOSE V9 / G9 / S9 Pro Receivers** | `291D:385D` (matched by USB product name) | Identifies plugged-in receiver without sending unsupported probes | 🧪 Pending real-device feedback |
| **MCHOSE V9 Turbo+ Receiver** | `3837:600A` | Dedicated USB HID battery & offline status | 🧪 Public protocol; pending real-device feedback |
| **Logitech HID++ 2.0 Peripherals** | Allowlisted receivers (Bolt `C548`, Unifying `C52B/C532`, Lightspeed `C539/C53F/C541/C545/C547/C54D`) & direct mice (G Pro / G502 Lightspeed / GPX) | Strict HID++ long-report collection check + `IRoot.Ping` handshake + `0x1004`/`0x1000`/`0x1001` battery; zero writes to unknown models | 🧪 Public HID++ 2.0 spec + mock tests; pending feedback |
| **Razer Wireless Peripherals (OpenRazer allowlist)** | 15 verified PIDs (Viper Ultimate / V2 Pro / V3 Pro, DeathAdder V3 Pro, Basilisk Ultimate / V3 Pro, Naga Pro, HyperPolling Dongle) | Deterministic per-model Transaction ID over 91-byte Feature report; zero writes to unknown models | 🧪 OpenRazer spec + mock tests; pending feedback |
| **Sony DualSense / DualShock 4** | `VID_054C` USB wired mode | Read-only background HID input report listener (zero writes) | 🧪 Public report spec + unit tests; pending feedback |
| **Other Generic USB Peripherals** | Windows `System.Devices.BatteryLife` & device properties | Classified via system device class & standard HID Top-Level Collection usage | 🧪 Generic support; private protocols require per-model support |

---

## FAQ

### Q1: Why does my 2.4 GHz mouse/headset show "Unknown" or not report battery?
Windows does not natively decode proprietary 2.4 GHz dongle protocols. To guarantee **zero accidental writes to unknown hardware**, private HID queries are only sent to explicitly allowlisted, protocol-verified models. Feel free to request support for your device via Issues.

### Q2: Why does a device say "Unconfirmed online"?
Many 2.4 GHz USB dongles always appear plugged in to Windows even when the wireless headset/mouse is turned off or uses older firmware that cannot report link status. The app clearly marks these as unconfirmed and excludes them from the online device count.

### Q3: Not getting battery readings on a supported Razer or Logitech device?
- Verify your device's USB `VID/PID` and connection mode are listed in the compatibility table above.
- Vendor suites like **Razer Synapse** can hold exclusive access to HID control collections on some models. Try closing the vendor software temporarily, clicking **Refresh**, and sharing your findings in an Issue.

### Q4: Why are there no low-battery popup notifications?
The app is designed to stay quiet and never interrupt games or full-screen work. Low battery (`≤ 20%`) is indicated directly by turning both the taskbar tray icon and panel battery icon red.

---

## Reporting Issues & Requesting New Devices

Real-world hardware reports and new device requests are always welcome! Open an issue using the **[Device compatibility template](https://github.com/LINOO-CH/WirelessDeviceManagement/issues/new/choose)** and include:

1. **Brand, exact model, and connection mode** (Bluetooth / 2.4 GHz dongle / wired USB, plus receiver firmware version if known).
2. **Anonymized USB VID / PID**:
   - In Device Manager: right-click device → **Properties** → **Details** → **Hardware Ids** (share only `VID_xxxx&PID_xxxx`).
   - Or run `pnputil /enum-devices /connected /bus USB` in PowerShell.
3. **Privacy reminder**: Please strip serial numbers, Bluetooth MAC addresses, and personal local file paths before submitting.

---

## Developer Guide (Build from Source)

### Prerequisites

- Windows 10 (19041+) / Windows 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`global.json` targets `10.0.100+`)

### Commands (PowerShell)

```powershell
# Build with warnings as errors (matches CI)
dotnet build WirelessDeviceManagement.csproj -c Release -warnaserror

# Run regression test suite
dotnet run --project tests/WirelessDeviceManagement.Tests.csproj -c Release

# Run the tray app
dotnet run --project WirelessDeviceManagement.csproj -c Release

# Publish a self-contained single-file binary (use win-arm64 for ARM64)
dotnet publish WirelessDeviceManagement.csproj -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -warnaserror
```

### Architecture

```text
├── Program.cs                 # Entry point (single-instance Mutex, PerMonitorV2 high DPI)
├── Models/
│   └── Peripheral.cs          # Peripheral model and battery/source/receiver enums
├── Settings/
│   └── LoginStartup.cs        # Current-user startup registry management & path sync
├── Discovery/
│   ├── WindowsDeviceApi.cs    # SetupAPI / CfgMgr32 P/Invoke & standard battery properties
│   └── PeripheralDiscovery.cs # Bluetooth, BLE GATT, HFP, Xbox, and USB discovery & merge
├── Protocols/
│   ├── HidTransport.cs        # hid.dll I/O, zero-write collection inspection, passive listener
│   ├── UsbBatteryReaders.cs   # Private USB HID coordinator + MCHOSE / Rainy75 readers
│   ├── LogitechHidppReader.cs # Logitech HID++ 2.0 allowlisted reader
│   ├── RazerReader.cs         # Razer OpenRazer allowlisted reader
│   └── SonyControllerReader.cs# Sony DualSense / DS4 read-only listener
├── Tray/
│   ├── TrayController.cs      # Tray lifecycle, watchers, unified click anchor, in-place refresh
│   ├── TrayTheme.cs           # Light/Dark/High-Contrast palette & Win11 DWM rounded frame
│   ├── TrayIconFactory.cs     # Theme-aware high-DPI vector tray icon renderer
│   └── DeviceMenuItem.cs      # Fluent two-line device cards, vector battery symbol & renderer
└── tests/
    └── ReceiverStatusChecks.cs# Protocol, zero-write mock transport, classification & UI tests
```

### Protocol References

- [Microsoft Bluetooth Battery Guidelines](https://learn.microsoft.com/en-us/windows-hardware/design/accessory-guidelines/bluetooth-accessory-guidelines/bluetooth-accessory-guidelines-battery-profiles-services)
- [Microsoft Gaming Input Battery API](https://learn.microsoft.com/en-us/windows/uwp/gaming/input-practices-for-games#get-the-state-of-the-battery)
- [MCHOSE A5 Protocol Docs](https://github.com/z750sasr/mchose-a5-pro-max-web-driver)
- [V9 & Rainy75 Compatibility Notes](https://github.com/wushuai0802/myfinder-device-battery/blob/main/docs/compatibility.md)
- [Linux `hid-logitech-hidpp` / Solaar](https://github.com/pwr-Solaar/Solaar) & [OpenRazer](https://github.com/openrazer/openrazer)

## License

Licensed under the [MIT License](LICENSE).
