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

双击与你的电脑架构匹配的 `.exe`。首次手动运行时，会看到 **「外设电量已启动」** 提示。如果希望以后登录 Windows 时自动运行，勾选 **「开机自动启动」**，再点击 **「开始使用」**。这个选项默认不勾选，之后也可以在托盘菜单里更改。启用开机自启后，应用会在登录时静默进入托盘。

> ⚠️ **遇到「Windows 已保护你的电脑」怎么办？**  
> 本项目为个人开源免费软件，未使用昂贵的商业代码签名证书，首次运行时 Windows Defender SmartScreen 可能会弹出蓝色提示窗口。你可以：
> 1. 点击提示窗中的 **「更多信息」** → **「仍要运行」** 即可正常启动；
> 2. 如果有顾虑，可以直接查看本仓库全部开源代码，或按文末「从源码自行构建」一节亲自编译。

### 4. 在任务栏找到应用

1. 关闭启动提示后，应用继续在**任务栏通知区域**运行。默认在屏幕右下角的隐藏区里，图标是一个横向电池。想让它一直显示，可以把它从隐藏区拖到时钟旁的通知区域
2. 左键或右键单击电池图标，会打开外设电量面板；将鼠标停在图标上可快速查看所有设备的简要电量。应用已在运行时，点击该图标或再次双击 `.exe` 均可打开面板。

---

## 设备兼容性一览

识别设备、确认在线状态以及读取电量取决于设备型号、固件版本与连接方式（同一设备切换蓝牙 / 2.4G / 有线时，公开的电量信息可能不同）。

> 📢 **说明与白名单原则**：
> - **蓝牙与 Windows 标准协议**不限品牌与型号，只要设备按系统标准上报电量即可开箱显示。
> - **2.4G 接收器与厂商私有 USB HID 协议**采用**严格白名单**机制：程序**只向下方明确列出的 `VID:PID` 型号**发送私有查询指令，避免对陌生外设误发写指令造成异常；未列出的同品牌型号仍会显示设备名与系统/蓝牙标准电量，但 2.4G 私有电量会保守显示「电量未知」。
> - 标为 **「待实机反馈」** 的型号均严格依据权威开源规范（Linux 内核 / Solaar / OpenRazer / HeadsetControl / Compx 公开协议）编写并通过模拟报文单测；如果你的设备未在表中（例如其他 ATK / VXE / 雷蛇 / HyperX 型号），点一下菜单里的 **「复制脱敏诊断信息」** 提 Issue 即可快速增补！

### 1. 通用标准协议（不限品牌，开箱即用）

| 协议 / 设备类别 | 适用范围 | 能力说明 | 当前验证状态 |
| :--- | :--- | :--- | :--- |
| **经典蓝牙耳机 / 外设** | 任意支持 Windows 标准属性或 HFP 免提电量的蓝牙外设 | 百分比电量 | ✅ 已实机验证（MCHOSE V9 Pro 蓝牙模式） |
| **Bluetooth LE（低功耗蓝牙）** | 任意公开标准 GATT Battery Service（`0x180F`）的蓝牙鼠标、键盘、耳机等 | 百分比电量（取决于设备是否公开标准服务） | 🧪 通用协议已实现，视具体设备而定 |
| **Xbox 无线手柄** | 蓝牙 `045E:02E0` / `02FD` / `0B05` / `0B13` / `0B22` | Windows 游戏控制器接口，支持电量档位与未上报电池降级保护 | ✅ 已实机验证 `02E0`；其余 PID 待实机反馈 |
| **其他通用 USB 外设** | 支持 Windows 标准 `System.Devices.BatteryLife` 属性的外设 | 按系统类别与标准 HID 用途识别设备并读取系统公开电量 | 🧪 通用支持；厂商私有协议需见下方白名单 |

### 2. USB / 2.4G 私有协议明确支持清单（白名单明细）

| 品牌 | 明确支持的型号与连接方式 | 精确 `VID:PID` | 能力与限制说明 | 当前验证状态 |
| :--- | :--- | :--- | :--- | :--- |
| **WOBKEY** | Rainy75 V2（USB 有线） | `36B0:3075` | 后台只读被动监听状态帧（零轮询阻塞） | ✅ 已实机验证 |
| **WOBKEY** | Rainy75 V2（2.4G 接收器） | `36B0:3071` | 后台只读被动监听；无帧时保留接收器提示 | 🧪 待实机反馈 |
| **MCHOSE 迈从** | A5 系列鼠标（2.4G 接收器） | `2023:F013` | 专用 USB HID 电量查询 | ✅ 已实机验证 |
| **MCHOSE 迈从** | A5 Pro Max（USB 有线） | `2023:F019` | 专用 USB HID 查询；失败自动回退系统电量 | 🧪 待实机反馈 |
| **MCHOSE 迈从** | V9 Pro 接收器（产品名 `MCHOSE V9 PRO`） | `291D:385D` | 固件 `≥ 0008` 查电量与离线状态；旧固件提示原因 | ✅ 固件 `0004` 降级提示已实机验证；`≥ 0008` 待反馈 |
| **MCHOSE 迈从** | G9 Pro 接收器（产品名 `MCHOSE G9 PRO`） | `291D:385D` | 固件 `≥ 0006` 查电量与离线状态 | 🧪 待实机反馈 |
| **MCHOSE 迈从** | V9 / G9 / S9 Pro 接收器（按产品名匹配） | `291D:385D` | 仅识别已插入接收器，不发不兼容探测指令 | 🧪 待实机反馈 |
| **MCHOSE 迈从** | V9 Turbo+ 接收器 | `3837:600A` | 专用 USB HID 电量与离线查询 | 🧪 依据公开协议接入，待实机反馈 |
| **Logitech 罗技** | Logi Bolt 接收器（支持其配对的 HID++ 2.0 键鼠） | `046D:C548` | `IRoot.Ping` 握手 + `SoftwareId` 轮换 + `0x1004`/`0x1000`/`0x1001` 多槽位读取 | 🧪 依据公开 HID++ 2.0 协议与模拟单测接入，待实机反馈 |
| **Logitech 罗技** | Unifying 优联接收器（支持其配对的 HID++ 2.0 键鼠） | `046D:C52B`、`046D:C532` | 同上（多槽位每轮重新识别，支持换绑） | 🧪 依据公开 HID++ 2.0 协议与模拟单测接入，待实机反馈 |
| **Logitech 罗技** | Lightspeed 接收器（支持其配对的 HID++ 2.0 无线外设） | `046D:C539`、`046D:C53F`、`046D:C541`、`046D:C545`、`046D:C547`、`046D:C54D` | 同上 | 🧪 依据公开 HID++ 2.0 协议与模拟单测接入，待实机反馈 |
| **Logitech 罗技** | G Pro Wireless / G502 Lightspeed / G Pro X Superlight（USB 直连） | `046D:C088`、`046D:C08D`、`046D:C094` | 直连 `0xFF` 通道读取电量；未列出的其他 `VID_046D` 型号零写入 | 🧪 依据公开 HID++ 2.0 协议与模拟单测接入，待实机反馈 |
| **Razer 雷蛇** | Viper Ultimate（有线 / 2.4G 接收器） | `1532:007A` / `1532:007B` | OpenRazer 91B Feature（`Tx=0x1F` + XOR 校验） | 🧪 依据 OpenRazer 协议与模拟单测接入，待实机反馈 |
| **Razer 雷蛇** | Basilisk Ultimate（有线 / 2.4G 接收器） | `1532:0086` / `1532:0088` | 同上 | 🧪 依据 OpenRazer 协议与模拟单测接入，待实机反馈 |
| **Razer 雷蛇** | Naga Pro（有线 / 2.4G 接收器） | `1532:008F` / `1532:0090` | 同上 | 🧪 依据 OpenRazer 协议与模拟单测接入，待实机反馈 |
| **Razer 雷蛇** | Viper V2 Pro（有线 / 2.4G 接收器） | `1532:00A5` / `1532:00A6` | 同上 | 🧪 依据 OpenRazer 协议与模拟单测接入，待实机反馈 |
| **Razer 雷蛇** | Basilisk V3 Pro（有线 / 2.4G 接收器） | `1532:00AA` / `1532:00AB` | 同上 | 🧪 依据 OpenRazer 协议与模拟单测接入，待实机反馈 |
| **Razer 雷蛇** | HyperPolling Wireless Dongle（4K/8K 接收器） | `1532:00B3` | 同上 | 🧪 依据 OpenRazer 协议与模拟单测接入，待实机反馈 |
| **Razer 雷蛇** | DeathAdder V3 Pro（有线 / 2.4G 接收器） | `1532:00B6` / `1532:00B7` | 同上 | 🧪 依据 OpenRazer 协议与模拟单测接入，待实机反馈 |
| **Razer 雷蛇** | Viper V3 Pro（有线 / 2.4G 接收器） | `1532:00C0` / `1532:00C1` | 同上；未列出的其他 `VID_1532` 型号零写入 | 🧪 依据 OpenRazer 协议与模拟单测接入，待实机反馈 |
| **Sony PlayStation** | DualSense / DualSense Edge（USB 有线） | `054C:0CE6`、`054C:0DF2` | 后台纯只读监听 64B 输入报表，零写操作 | 🧪 依据公开报表规范接入，待实机反馈 |
| **Sony PlayStation** | DualShock 4（USB 有线） | `054C:05C4`、`054C:09CC`、`054C:0BA0` | 后台纯只读监听 64B 输入报表，零写操作 | 🧪 依据公开报表规范接入，待实机反馈 |
| **VXE / ATK** | VXE R1 SE+（2.4G 1K 接收器 / USB 有线） | `3554:F58E`、`373B:1085` / `3554:F58F` | Compx `0xFF02:0x0002` 17B 协议（`0x08 0x04` + `0x55` 校验和）；**暂仅含此 3 个 PID**，其余 ATK/VXE/VGN 型号待收集诊断后增补 | 🧪 依据公开 Compx 协议与模拟单测接入，待实机反馈 |
| **HyperX 极度未知** | Cloud Alpha Wireless（2.4G 接收器） | `03F0:098D` | `0xFF43:0x0202` 集合 `0x21 0xBB 0x0B` 查电量与离线；其余 `VID_03F0` 设备零写入 | 🧪 依据 HeadsetControl 公开协议与模拟单测接入，待实机反馈 |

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

1. **推荐：一键复制脱敏诊断信息（最省事）**  
   先插上需要反馈的外设 → 点击托盘菜单中的 **「复制脱敏诊断信息」** → 直接粘贴到 Issue 中。导出的 Markdown 报告会自动包含当前识别结果、脱敏后的 `VID_xxxx&PID_xxxx` 与 HID 集合签名（`UsagePage / Usage`、报表长度、Report ID），并**自动剔除序列号、蓝牙 MAC 地址与个人本地路径**。
2. **补充说明**：注明**品牌、完整型号与连接方式**（蓝牙 / 2.4G 接收器 / 有线；如有接收器固件版本号请一并写上），以及官方驱动里看到的真实电量。
3. **如无法打开程序，也可手动查看 `VID/PID`**：
   - 打开「设备管理器」→ 右键外设「属性」→「详细信息」→ 下拉选择「硬件 ID」，仅复制 `VID_xxxx&PID_xxxx` 两段（或 PowerShell 运行 `pnputil /enum-devices /connected /bus USB`）。
   - 手动收集时请**务必自行删除设备序列号、完整蓝牙 MAC 地址和个人本地路径**。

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
├── Program.cs                 # 应用入口（单实例 Mutex、二次启动唤醒事件、PerMonitorV2 高 DPI）
├── Models/
│   └── Peripheral.cs          # 外设数据模型与电量/来源状态枚举
├── Settings/
│   ├── AppStrings.cs          # 中英文界面自动切换文本表（跟随 Windows 显示语言）
│   ├── FirstLaunchSettings.cs # 首次手动启动引导完成标记持久化
│   ├── LoginStartup.cs        # 当前用户开机自启注册表管理与路径同步
│   └── UpdateChecker.cs       # 手动检查 GitHub Releases 更新（零后台联网）
├── Discovery/
│   ├── WindowsDeviceApi.cs    # SetupAPI / CfgMgr32 Win32 API 封装与标准电量属性读取
│   ├── PeripheralDiscovery.cs # 通用发现管线（蓝牙、BLE GATT、HFP、Xbox、USB 分类与合并）
│   └── DiagnosticExporter.cs  # 一键隐私脱敏 Markdown 诊断信息导出
├── Protocols/
│   ├── HidTransport.cs        # hid.dll 底层通信、零写入集合检测与后台被动监听引擎
│   ├── UsbBatteryReaders.cs   # USB HID 私有协议协调器与迈从 / Rainy75 协议
│   ├── LogitechHidppReader.cs # 罗技 HID++ 2.0 权威白名单读取器（含 SoftwareId 轮换）
│   ├── RazerReader.cs         # 雷蛇 OpenRazer 权威白名单读取器
│   ├── SonyControllerReader.cs# Sony DualSense / DS4 纯只读监听读取器
│   ├── CompxMouseReader.cs    # VXE / ATK（Compx 17 字节协议）权威白名单读取器
│   └── HyperXHeadsetReader.cs # HyperX Cloud Alpha Wireless 权威白名单读取器
├── Tray/
│   ├── TrayController.cs      # 托盘生命周期、事件监听、悬停状态机、唤醒与菜单交互
│   ├── StartupGuide.cs        # 首次手动启动 Windows 原生 TaskDialog 引导
│   ├── TrayHoverPopup.cs      # 极简 Fluent 托盘悬停全设备电量速览浮层
│   ├── TrayTheme.cs           # 深浅色/高对比度配色、Win11 DWM 圆角与字体/矢量绘制工具
│   ├── TrayIconFactory.cs     # 自适应深浅色任务栏的高 DPI 矢量托盘图标
│   └── DeviceMenuItem.cs      # 现代 Fluent 双行设备项、矢量电池符号与自绘渲染器
├── assets/
│   ├── app.ico                # 嵌入可执行文件的多分辨率 Fluent 应用图标
│   └── preview.png            # 界面预览图
└── tests/
    └── ReceiverStatusChecks.cs# 协议解析、零写入保护、分类逻辑、双语与 UI 回归测试
```

### 参考资料

- [微软蓝牙电量规范](https://learn.microsoft.com/en-us/windows-hardware/design/accessory-guidelines/bluetooth-accessory-guidelines/bluetooth-accessory-guidelines-battery-profiles-services)
- [微软游戏手柄电量说明](https://learn.microsoft.com/en-us/windows/uwp/gaming/input-practices-for-games#get-the-state-of-the-battery)
- [MCHOSE A5 协议文档](https://github.com/z750sasr/mchose-a5-pro-max-web-driver)
- [V9 与 Rainy75 兼容性记录](https://github.com/wushuai0802/myfinder-device-battery/blob/main/docs/compatibility.md)
- [Linux `hid-logitech-hidpp` / Solaar](https://github.com/pwr-Solaar/Solaar) & [OpenRazer](https://github.com/openrazer/openrazer)

## 许可证

本项目基于 [MIT License](LICENSE) 开源。
