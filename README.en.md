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

Double-click the `.exe` for your PC architecture. On the first manual launch, a dialog titled **"Peripheral Battery is running"** explains where to find the tray icon. To start the app automatically when you sign in to Windows, check **"Launch at startup"** and click **"Get started"**. This option is off by default and can be changed anytime in the tray menu. Once enabled, the app starts silently into the system tray at sign-in.

> ⚠️ **Seeing "Windows protected your PC" (SmartScreen)?**  
> Because this is a free, community open-source project without a paid commercial code-signing certificate, Windows SmartScreen may show a warning on first launch:
> 1. Click **"More info"** → **"Run anyway"** to launch normally.
> 2. If you prefer, you can inspect the full source code in this repository and build the executable yourself using the instructions below.

### 4. Find the App in the Taskbar

1. After closing the welcome dialog, the app continues running in the **system tray notification area**. By default it appears inside the hidden icons overflow (`^`) at the bottom-right corner as a horizontal battery icon. Drag it out onto the taskbar next to the clock if you want it always visible.
2. Left-click or right-click the battery icon to open the panel, or hover over it to quickly view the battery level of all connected devices. When the app is already running, click this icon or launch the `.exe` again to open the panel directly.

---

## Device Compatibility

Device detection, online confirmation, and battery reporting depend on the hardware model, firmware version, and connection mode (Bluetooth vs. 2.4 GHz dongle vs. wired USB).

> 📢 **Compatibility & Strict Allowlist Policy**:
> - **Bluetooth & standard Windows battery APIs** work across any brand/model that reports standard OS battery data.
> - **2.4 GHz dongles & vendor-private USB HID protocols** use a **strict `VID:PID` allowlist**: the app **only** sends private write queries to the exact `VID:PID` models listed below so unlisted hardware is never disturbed. Unlisted models from the same vendor still appear by name and use standard Windows/Bluetooth readings, while proprietary 2.4 GHz battery safely displays **Unknown**.
> - Models marked **"Pending real-device feedback"** are built from established open specs (Linux kernel, Solaar, OpenRazer, HeadsetControl, Compx) and covered by simulated packet tests. If your model (such as other ATK / VXE / Razer / HyperX PIDs) is not listed yet, click **Copy diagnostics** in the tray menu and open an Issue!

### 1. Standard OS & Bluetooth Protocols (Brand-Agnostic)

| Protocol / Category | Scope | Capabilities | Verification Status |
| :--- | :--- | :--- | :--- |
| **Classic Bluetooth headsets / peripherals** | Any Bluetooth device reporting Windows standard property or HFP battery | Percentage battery | ✅ Hardware-verified (MCHOSE V9 Pro Bluetooth) |
| **Bluetooth LE peripherals** | Any BLE mouse, keyboard, or headset exposing GATT Battery Service (`0x180F`) | Percentage battery (depends on device exposure) | 🧪 Generic protocol implemented; depends on device |
| **Xbox Wireless Controller** | Bluetooth `045E:02E0` / `02FD` / `0B05` / `0B13` / `0B22` | Windows Gaming Input battery levels with unreported-battery fallback protection | ✅ Verified on `02E0`; other PIDs pending feedback |
| **Other Generic USB Peripherals** | USB devices exposing Windows `System.Devices.BatteryLife` | Classified via system device class & standard HID Top-Level Collection usage | 🧪 Generic support; private protocols see allowlist below |

### 2. Explicit USB / 2.4 GHz Private Protocol Allowlist

| Brand | Explicitly Supported Models & Modes | Exact `VID:PID` | Capabilities & Notes | Verification Status |
| :--- | :--- | :--- | :--- | :--- |
| **WOBKEY** | Rainy75 V2 (USB wired) | `36B0:3075` | Read-only background passive HID listener (0 ms polling block) | ✅ Hardware-verified |
| **WOBKEY** | Rainy75 V2 (2.4G dongle) | `36B0:3071` | Read-only passive listener; keeps unconfirmed receiver entry when idle | 🧪 Pending real-device feedback |
| **MCHOSE** | A5 Series Mice (2.4G dongle) | `2023:F013` | Dedicated USB HID battery query | ✅ Hardware-verified |
| **MCHOSE** | A5 Pro Max (USB wired) | `2023:F019` | Dedicated USB HID query; falls back to Windows battery on failure | 🧪 Pending real-device feedback |
| **MCHOSE** | V9 Pro Receiver (product `MCHOSE V9 PRO`) | `291D:385D` | FW `≥ 0008` battery & offline status; older FW explains limitation | ✅ FW `0004` fallback verified; `≥ 0008` pending feedback |
| **MCHOSE** | G9 Pro Receiver (product `MCHOSE G9 PRO`) | `291D:385D` | FW `≥ 0006` battery & offline status | 🧪 Pending real-device feedback |
| **MCHOSE** | V9 / G9 / S9 Pro Receivers (matched by USB product name) | `291D:385D` | Identifies plugged-in receiver without sending unsupported probes | 🧪 Pending real-device feedback |
| **MCHOSE** | V9 Turbo+ Receiver | `3837:600A` | Dedicated USB HID battery & offline status | 🧪 Public protocol; pending real-device feedback |
| **Logitech** | Logi Bolt Receiver (paired HID++ 2.0 mice/keyboards) | `046D:C548` | `IRoot.Ping` handshake + `SoftwareId` rotation + `0x1004`/`0x1000`/`0x1001` multi-slot read | 🧪 Public HID++ 2.0 spec + mock tests; pending feedback |
| **Logitech** | Unifying Receiver (paired HID++ 2.0 mice/keyboards) | `046D:C52B`, `046D:C532` | Same as above (re-identifies slots on each cycle for re-pairing) | 🧪 Public HID++ 2.0 spec + mock tests; pending feedback |
| **Logitech** | Lightspeed Receivers (paired HID++ 2.0 peripherals) | `046D:C539`, `046D:C53F`, `046D:C541`, `046D:C545`, `046D:C547`, `046D:C54D` | Same as above | 🧪 Public HID++ 2.0 spec + mock tests; pending feedback |
| **Logitech** | G Pro Wireless / G502 Lightspeed / G Pro X Superlight (USB wired) | `046D:C088`, `046D:C08D`, `046D:C094` | Direct `0xFF` HID++ query; zero writes to unlisted `VID_046D` models | 🧪 Public HID++ 2.0 spec + mock tests; pending feedback |
| **Razer** | Viper Ultimate (wired / 2.4G dongle) | `1532:007A` / `1532:007B` | OpenRazer 91B Feature (`Tx=0x1F` + XOR checksum) | 🧪 OpenRazer spec + mock tests; pending feedback |
| **Razer** | Basilisk Ultimate (wired / 2.4G dongle) | `1532:0086` / `1532:0088` | Same as above | 🧪 OpenRazer spec + mock tests; pending feedback |
| **Razer** | Naga Pro (wired / 2.4G dongle) | `1532:008F` / `1532:0090` | Same as above | 🧪 OpenRazer spec + mock tests; pending feedback |
| **Razer** | Viper V2 Pro (wired / 2.4G dongle) | `1532:00A5` / `1532:00A6` | Same as above | 🧪 OpenRazer spec + mock tests; pending feedback |
| **Razer** | Basilisk V3 Pro (wired / 2.4G dongle) | `1532:00AA` / `1532:00AB` | Same as above | 🧪 OpenRazer spec + mock tests; pending feedback |
| **Razer** | HyperPolling Wireless Dongle (4K/8K) | `1532:00B3` | Same as above | 🧪 OpenRazer spec + mock tests; pending feedback |
| **Razer** | DeathAdder V3 Pro (wired / 2.4G dongle) | `1532:00B6` / `1532:00B7` | Same as above | 🧪 OpenRazer spec + mock tests; pending feedback |
| **Razer** | Viper V3 Pro (wired / 2.4G dongle) | `1532:00C0` / `1532:00C1` | Same as above; zero writes to unlisted `VID_1532` models | 🧪 OpenRazer spec + mock tests; pending feedback |
| **Sony PlayStation** | DualSense / DualSense Edge (USB wired) | `054C:0CE6`, `054C:0DF2` | Read-only 64B HID input listener (zero writes) | 🧪 Public report spec + unit tests; pending feedback |
| **Sony PlayStation** | DualShock 4 (USB wired) | `054C:05C4`, `054C:09CC`, `054C:0BA0` | Read-only 64B HID input listener (zero writes) | 🧪 Public report spec + unit tests; pending feedback |
| **VXE / ATK** | VXE R1 SE+ (2.4G 1K dongle / USB wired) | `3554:F58E`, `373B:1085` / `3554:F58F` | Compx `0xFF02:0x0002` 17B protocol (`0x08 0x04` + `0x55` checksum); **only these 3 PIDs currently** — submit diagnostics for other ATK/VXE/VGN models | 🧪 Public Compx spec + mock tests; pending feedback |
| **HyperX** | Cloud Alpha Wireless (2.4G dongle) | `03F0:098D` | `0xFF43:0x0202` collection `0x21 0xBB 0x0B` battery & offline read; zero writes to other `VID_03F0` devices | 🧪 HeadsetControl spec + mock tests; pending feedback |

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

1. **Recommended: One-click sanitized diagnostics (fastest)**  
   Connect your peripheral → click **Copy diagnostics** in the tray menu → paste directly into your Issue. The generated Markdown report automatically includes detected devices, sanitized `VID_xxxx&PID_xxxx` IDs, and HID collection signatures (`UsagePage / Usage`, report lengths, Report IDs), while **automatically stripping serial numbers, Bluetooth MAC addresses, and local user paths**.
2. **Extra context**: Mention the **brand, exact model, and connection mode** (Bluetooth / 2.4 GHz dongle / wired USB, plus receiver firmware version if known) and the actual battery reading shown by official vendor software.
3. **Manual fallback (if the app cannot be opened)**:
   - In Device Manager: right-click device → **Properties** → **Details** → **Hardware Ids** (share only `VID_xxxx&PID_xxxx`), or run `pnputil /enum-devices /connected /bus USB` in PowerShell.
   - Please strip serial numbers, Bluetooth MAC addresses, and personal local file paths manually before submitting.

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
├── Program.cs                 # Entry point (single-instance Mutex, activation wakeup, PerMonitorV2 DPI)
├── Models/
│   └── Peripheral.cs          # Peripheral model and battery/source/receiver enums
├── Settings/
│   ├── AppStrings.cs          # Automatic ZH/EN localization following Windows UI language
│   ├── FirstLaunchSettings.cs # First-launch guide completion persistence
│   ├── LoginStartup.cs        # Current-user startup registry management & path sync
│   └── UpdateChecker.cs       # Manual-only GitHub Releases update checker
├── Discovery/
│   ├── WindowsDeviceApi.cs    # SetupAPI / CfgMgr32 P/Invoke & standard battery properties
│   ├── PeripheralDiscovery.cs # Bluetooth, BLE GATT, HFP, Xbox, and USB discovery & merge
│   └── DiagnosticExporter.cs  # One-click privacy-sanitized Markdown diagnostic exporter
├── Protocols/
│   ├── HidTransport.cs        # hid.dll I/O, zero-write collection inspection, passive listener
│   ├── UsbBatteryReaders.cs   # Private USB HID coordinator + MCHOSE / Rainy75 readers
│   ├── LogitechHidppReader.cs # Logitech HID++ 2.0 allowlisted reader (with SoftwareId rotation)
│   ├── RazerReader.cs         # Razer OpenRazer allowlisted reader
│   ├── SonyControllerReader.cs# Sony DualSense / DS4 read-only listener
│   ├── CompxMouseReader.cs    # VXE / ATK (Compx 17-byte protocol) allowlisted reader
│   └── HyperXHeadsetReader.cs # HyperX Cloud Alpha Wireless allowlisted reader
├── Tray/
│   ├── TrayController.cs      # Tray lifecycle, watchers, hover state machine, wakeup & menu
│   ├── StartupGuide.cs        # Native TaskDialog first-launch guide
│   ├── TrayHoverPopup.cs      # Minimal Fluent hover summary card for all devices
│   ├── TrayTheme.cs           # Light/Dark/High-Contrast palette, DWM corners & shared drawing
│   ├── TrayIconFactory.cs     # Theme-aware high-DPI vector tray icon renderer
│   └── DeviceMenuItem.cs      # Fluent two-line device cards, vector battery symbol & renderer
├── assets/
│   ├── app.ico                # Multi-resolution Fluent application icon embedded in the .exe
│   └── preview.png            # UI preview image
└── tests/
    └── ReceiverStatusChecks.cs# Protocol, zero-write mock transport, i18n, diagnostics & UI tests
```

### Protocol References

- [Microsoft Bluetooth Battery Guidelines](https://learn.microsoft.com/en-us/windows-hardware/design/accessory-guidelines/bluetooth-accessory-guidelines/bluetooth-accessory-guidelines-battery-profiles-services)
- [Microsoft Gaming Input Battery API](https://learn.microsoft.com/en-us/windows/uwp/gaming/input-practices-for-games#get-the-state-of-the-battery)
- [MCHOSE A5 Protocol Docs](https://github.com/z750sasr/mchose-a5-pro-max-web-driver)
- [V9 & Rainy75 Compatibility Notes](https://github.com/wushuai0802/myfinder-device-battery/blob/main/docs/compatibility.md)
- [Linux `hid-logitech-hidpp` / Solaar](https://github.com/pwr-Solaar/Solaar) & [OpenRazer](https://github.com/openrazer/openrazer)

## License

Licensed under the [MIT License](LICENSE).
