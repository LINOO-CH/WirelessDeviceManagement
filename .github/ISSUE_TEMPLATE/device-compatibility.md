---
name: 设备兼容性 / Device compatibility
about: Report device detection, connection, or battery issues
title: '[设备] '
---

**品牌、完整型号和固件版本 / Model and firmware**

**连接方式 / Connection**

经典蓝牙、BLE、2.4 GHz USB 接收器或 USB 线缆。接收器有独立固件时，请同时注明其版本。

**Windows 版本、应用版本或提交号 / Windows and app versions**

**托盘表现和复现步骤 / Tray behavior and steps to reproduce**

请说明 Windows 设置或厂商软件能否看到电量，以及应用是在启动、重新连接还是切换连接模式后出现问题。

**脱敏诊断信息（推荐一键粘贴） / Sanitized diagnostics (recommended)**

点击托盘菜单里的 **「复制脱敏诊断信息」 / `Copy diagnostics`** 并直接粘贴到这里（会自动包含 `VID_xxxx&PID_xxxx` 与 HID 集合签名，并剔除序列号、蓝牙 MAC 与本地路径）。

如无法打开应用，也可在设备管理器「属性 → 详细信息 → 硬件 ID」中仅复制 `VID_` 和 `PID_` 两段；提交前请务必移除蓝牙地址、序列号和本地文件路径。
