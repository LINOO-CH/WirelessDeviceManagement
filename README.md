# Wireless Device Management

<p align="center">
  <b>简体中文</b> · <a href="README.en.md">English</a>
</p>

一款轻量级、零第三方依赖的 **Windows 系统托盘外设电量监控工具**，用来在任务栏一眼查看鼠标、键盘、耳机、手柄等有线与无线外设的剩余电量和连接状态。

<p align="center">
  <img src="assets/preview.png" alt="Wireless Device Management 托盘面板预览" width="340" />
</p>

## 特性亮点

- **绿色单文件，免安装免驱动**：下载 `.exe` 直接双击运行，不依赖庞大的厂商控制中心（如 G HUB / Synapse），也不安装任何系统驱动或后台服务。
- **现代 Windows 11 Fluent 风格**：自动适配 Windows 深色 / 浅色与高对比度主题、Win11 原生圆角窗口，高 DPI 下矢量电池图标与文字清晰锐利。
- **低打扰常驻托盘**：启动自动预读，设备插拔自动防抖刷新，每 15 秒静默轮询；不弹广告、不弹打扰气泡。
- **严格零误写安全保护**：对私有 USB HID 协议采取精确白名单与固件门槛保护，绝不向未知型号发送盲探写指令；未知外设自动回退至 Windows 原生属性或标准蓝牙电量。

---

## 快速上手（普通用户教程）

### 1. 系统要求

- **操作系统**：Windows 10（2004 / 19041 及以上），推荐使用 **Windows 11**。
- **运行环境**：发布页提供的可执行文件为自包含单文件，**无需额外安装 .NET 运行时**。

### 2. 下载与选择版本

前往本仓库右侧的 **[Releases](https://github.com/LINOO-CH/WirelessDeviceManagement/releases)** 页面（或在 [Actions](https://github.com/LINOO-CH/WirelessDeviceManagement/actions) 最新构建产物中）下载适合你电脑架构的版本：

| 文件名 | 适用设备 |
| :--- | :--- |
| `WirelessDeviceManagement-win-x64.exe` | **绝大多数 Windows 电脑**（Intel / AMD 64 位处理器） |
| `WirelessDeviceManagement-win-arm64.exe` | Windows ARM64 设备（如高通骁龙笔记本 / Surface Pro X 等） |

> 💡 **建议**：将下载好的 `.exe` 放入一个固定目录（例如 `C:\Tools\WirelessDeviceManagement\`），不要直接放在临时文件夹或桌面回收站附近，方便后续开启开机自启。

### 3. 首次运行与 SmartScreen 提示

双击运行 `WirelessDeviceManagement-win-x64.exe` 后，程序会静默出现在屏幕右下角的**系统托盘通知区域**（如果被折叠，请点击任务栏右下角向上的 `^` 箭头，可把电池图标拖到任务栏外侧常驻）。

> ⚠️ **遇到「Windows 已保护你的电脑」怎么办？**  
> 本项目为个人开源免费软件，未使用昂贵的商业代码签名证书，首次运行时 Windows Defender SmartScreen 可能会弹出蓝色提示窗口。你可以：
> 1. 点击提示窗中的 **「更多信息」** → **「仍要运行」** 即可正常启动；
> 2. 如果有顾虑，可以直接查看本仓库全部开源代码，或按文末「从源码自行构建」一节亲自编译。

### 4. 日常使用与界面说明

- **打开面板**：**左键或右键**单击任务栏托盘图标，菜单会固定在图标上方同一位置弹出。
- **看懂电量与颜色**：
  - 🟢 **绿色**（`> 50%`）：电量充足
  - 🟠 **琥珀色**（`21% ~ 50%`）：电量中等 / 较低
  - 🔴 **红色**（`≤ 20%`）：低电量提醒（任务栏图标也会同步变红）
  - ⚪ **灰色空电池（电量未知）**：当前连接方式未提供可用电量数据
- **看懂顶部计数与副标题**：
  - 顶部右侧的 **「N 台已连接」** 仅统计**已确认在线的外设**，不会把仅插着但未确认设备在线的无线接收器算进去。
  - 将鼠标**悬停在托盘图标**上可查看摘要；**悬停在任意设备行**上可查看详细连接方式、读数来源（Windows 设备属性 / 蓝牙免提 HFP / BLE GATT / USB HID）或接收器未读到电量的具体原因（例如接收器固件过旧）。
- **立即刷新**：点击菜单中的 **「立即刷新」** 会保持面板打开并在原地实时更新列表，无需重新点开菜单。
- **开机自动启动**：勾选 **「开机自动启动」** 后会写入当前用户注册表启动项（默认关闭）。若后续移动了 `.exe` 的存放位置，程序下次启动会自动同步更新启动路径。
- **完全卸载**：取消勾选「开机自动启动」→ 点击「退出」→ 直接删除 `.exe` 文件即可，无残留文件或后台服务。

---

## 设备兼容性一览

识别设备、确认在线状态以及读取电量取决于设备型号、固件版本与连接方式（同一设备切换蓝牙 / 2.4G / 有线时，公开的电量信息可能不同）。

> 📢 **诚实说明**：作者手头无法覆盖市面上所有品牌的实机硬件。表中标为 **「待实机验证」** 的设备均严格依据权威开源协议规范（Linux 内核 / Solaar / OpenRazer / 公开 HID 规范）编写并通过模拟报文单测，欢迎拥有对应设备的用户实机测试后在 Issues 中反馈！

| 设备 / 协议 | 连接与标识 | 能力说明 | 当前验证状态 |
| :--- | :--- | :--- | :--- |
| **经典蓝牙耳机 / 外设** | Windows 标准属性 + HFP 免提 | 百分比电量 | ✅ 已实机验证（MCHOSE V9 Pro 蓝牙模式） |
| **Bluetooth LE（低功耗蓝牙）** | Windows 属性 + 标准 GATT Battery Service (`0x180F`) | 百分比电量（取决于设备是否公开标准服务） | 🧪 通用协议已实现，视具体设备而定 |
| **Xbox 无线手柄** | 蓝牙 `045E:02E0 / 02FD / 0B05 / 0B13 / 0B22` | Windows 游戏控制器接口，支持电量档位与未上报电池降级保护 | ✅ 已实机验证 `02E0`；其余 PID 待实机反馈 |
| **WOBKEY Rainy75 V2** | USB 有线 `36B0:3075` / 2.4G 接收器 `36B0:3071` | 后台只读被动监听固件状态帧（零轮询阻塞） | ✅ 有线 `3075` 已实机验证；接收器 `3071` 待反馈 |
| **MCHOSE A5 系列鼠标** | 2.4G 接收器 `2023:F013` / A5 Pro Max 有线 `2023:F019` | 专用 USB HID 电量查询；有线查询失败时自动回退系统电量 | ✅ 接收器 `F013` 已实机验证；有线 `F019` 待反馈 |
| **MCHOSE V9 Pro / G9 Pro 接收器** | `291D:385D`（按产品名与固件版本门控） | V9 Pro 固件 `≥ 0008` / G9 Pro `≥ 0006` 查电量与离线状态；旧固件提示原因 | ✅ 固件 `0004` 降级提示已实机验证；高版本读数待反馈 |
| **MCHOSE V9 / G9 / S9 Pro 接收器** | `291D:385D`（按产品名精确区分） | 仅标注接收器，不发不兼容探测指令 | 🧪 待实机反馈 |
| **MCHOSE V9 Turbo+ 接收器** | `3837:600A` | 专用 USB HID 电量与离线查询 | 🧪 依据公开协议接入，待实机反馈 |
| **罗技 HID++ 2.0 无线外设** | 已知接收器（Bolt `C548`、Unifying `C52B/C532`、Lightspeed `C539/C53F/C541/C545/C547/C54D`）及部分直连鼠标（G Pro / G502 Lightspeed / GPX） | 严格校验 HID++ 长包集合与 `IRoot.Ping` 握手后读取设备名与 `0x1004`/`0x1000`/`0x1001` 电量；未知型号零写入 | 🧪 依据公开 HID++ 2.0 协议与模拟单测接入，待实机反馈 |
| **雷蛇无线外设（OpenRazer 白名单）** | Viper Ultimate / V2 Pro / V3 Pro、DeathAdder V3 Pro、Basilisk Ultimate / V3 Pro、Naga Pro、HyperPolling Dongle 等 15 个已核对 PID | 按型号绑定的确定性 Transaction ID 读取 91 字节 Feature 电量；未知型号零写入 | 🧪 依据 OpenRazer 公开协议与模拟单测接入，待实机反馈 |
| **Sony DualSense / DualShock 4** | `VID_054C` USB 有线模式 | 后台纯只读监听输入报表解析电量，零写操作 | 🧪 依据公开报表规范接入，待实机反馈 |
| **其他通用 USB 外设** | Windows 标准 `System.Devices.BatteryLife` 与设备属性 | 按系统类别与标准 HID 用途识别设备并读取系统公开电量 | 🧪 通用支持；厂商私有协议需逐型号适配 |

---

## 常见问题（FAQ）

### Q1：为什么我的 2.4G 无线鼠标/耳机只显示「电量未知」，或者没有出现在列表里？
Windows 系统默认不解析各厂商私有的 2.4G 接收器电量协议。为确保**绝对不会向陌生外设误发写指令导致设备异常**，本程序只对明确列入白名单且经过协议校验的型号发送私有 HID 查询。如果你的设备尚未在兼容列表内，欢迎按下方教程提交适配请求。

### Q2：为什么我的设备在列表里显示「USB 接收器 · 未确认在线」？
许多 2.4G 无线接收器在电脑上始终处于“已插入”状态，但接收器固件过旧或不支持查询无线外设是否开机。此时工具会如实标注「未确认在线」，并且不会把它计入顶部的在线设备台数。

### Q3：使用雷蛇 / 罗技外设时读不到电量？
- 请先确认你的设备连接方式和 `VID/PID` 是否在上方白名单中；
- 如果同时在后台运行 **Razer Synapse** 等官方驱动软件，部分型号的 HID 控制通道可能会被官方软件独占占用，可尝试先关闭官方驱动后点击「立即刷新」对比测试，并欢迎提 Issue 告知实测表现。

### Q4：为什么没有低电量弹窗或系统通知？
本项目定位为安静、轻量的托盘工具，避免打断游戏或全屏工作。低电量（`≤ 20%`）会通过**任务栏托盘图标变红**和**面板红色电池标识**直观提醒。

---

## 反馈 Bug 与申请适配新设备

非常欢迎大家提交实机验证结果或新设备适配申请！请前往本仓库 **[Issues → 新建 Issue → 选择「设备兼容性 / Device compatibility」](https://github.com/LINOO-CH/WirelessDeviceManagement/issues/new/choose)** 模板填写：

1. **品牌、完整型号与连接方式**（蓝牙 / 2.4G 接收器 / 有线；如有接收器固件版本号请一并注明）；
2. **USB VID / PID（脱敏提供）**：
   - 方法 A：打开「设备管理器」→ 右键外设「属性」→「详细信息」→ 下拉选择「硬件 ID」，仅复制 `VID_xxxx&PID_xxxx` 两段；
   - 方法 B：在 PowerShell 运行 `pnputil /enum-devices /connected /bus USB` 查找对应设备。
3. **隐私提醒**：提交 Issue 前请**务必删除设备序列号、完整蓝牙 MAC 地址和个人本地路径**。

---

## 开发者指南（从源码构建）

### 环境要求

- Windows 10 (19041+) / Windows 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)（`global.json` 要求 `10.0.100+`）

### 常用命令（PowerShell）

```powershell
# 编译（与 CI 一致，将警告视为错误）
dotnet build WirelessDeviceManagement.csproj -c Release -warnaserror

# 运行回归测试
dotnet run --project tests/WirelessDeviceManagement.Tests.csproj -c Release

# 运行应用
dotnet run --project WirelessDeviceManagement.csproj -c Release

# 生成单文件自包含可执行程序（ARM64 请将 win-x64 改为 win-arm64）
dotnet publish WirelessDeviceManagement.csproj -c Release -r win-x64 --self-contained `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -warnaserror
```

### 代码结构

```text
├── Program.cs                 # 应用入口（单实例 Mutex、PerMonitorV2 高 DPI）
├── Models/
│   └── Peripheral.cs          # 外设数据模型与电量/来源状态枚举
├── Settings/
│   └── LoginStartup.cs        # 当前用户开机自启注册表管理与路径同步
├── Discovery/
│   ├── WindowsDeviceApi.cs    # SetupAPI / CfgMgr32 Win32 API 封装与标准电量属性读取
│   └── PeripheralDiscovery.cs # 通用发现管线（蓝牙、BLE GATT、HFP、Xbox、USB 分类与合并）
├── Protocols/
│   ├── HidTransport.cs        # hid.dll 底层通信、零写入集合检测与后台被动监听引擎
│   ├── UsbBatteryReaders.cs   # USB HID 私有协议协调器与迈从 / Rainy75 协议
│   ├── LogitechHidppReader.cs # 罗技 HID++ 2.0 权威白名单读取器
│   ├── RazerReader.cs         # 雷蛇 OpenRazer 权威白名单读取器
│   └── SonyControllerReader.cs# Sony DualSense / DS4 纯只读监听读取器
├── Tray/
│   ├── TrayController.cs      # 托盘生命周期、事件监听、统一左右键锚定与菜单交互
│   ├── TrayTheme.cs           # 深浅色/高对比度配色、Win11 DWM 圆角与字体工具
│   ├── TrayIconFactory.cs     # 自适应深浅色任务栏的高 DPI 矢量托盘图标
│   └── DeviceMenuItem.cs      # 现代 Fluent 双行设备项、矢量电池符号与自绘渲染器
└── tests/
    └── ReceiverStatusChecks.cs# 协议解析、零写入保护、分类逻辑与菜单布局回归测试
```

### 参考资料

- [微软蓝牙电量规范](https://learn.microsoft.com/en-us/windows-hardware/design/accessory-guidelines/bluetooth-accessory-guidelines/bluetooth-accessory-guidelines-battery-profiles-services)
- [微软游戏手柄电量说明](https://learn.microsoft.com/en-us/windows/uwp/gaming/input-practices-for-games#get-the-state-of-the-battery)
- [MCHOSE A5 协议文档](https://github.com/z750sasr/mchose-a5-pro-max-web-driver)
- [V9 与 Rainy75 兼容性记录](https://github.com/wushuai0802/myfinder-device-battery/blob/main/docs/compatibility.md)
- [Linux `hid-logitech-hidpp` / Solaar](https://github.com/pwr-Solaar/Solaar) & [OpenRazer](https://github.com/openrazer/openrazer)

## 许可证

本项目基于 [MIT License](LICENSE) 开源。
