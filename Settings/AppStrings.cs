using System;
using System.Collections.Generic;
using System.Globalization;

namespace WirelessDeviceManagement;

internal static class AppStrings
{
    internal static bool? OverrideChinese { get; set; }

    internal static bool UseChinese => OverrideChinese ?? IsChineseCulture(CultureInfo.CurrentUICulture);

    internal static bool IsChineseCulture(CultureInfo culture) =>
        culture.TwoLetterISOLanguageName.Equals("zh", StringComparison.OrdinalIgnoreCase);

    internal static string T(string zh, string en) => UseChinese ? zh : en;

    // App & menu headers
    internal static string AppTitle => T("外设电量", "Peripheral Battery");
    internal static string TrayFallbackName => T("无线设备", "Wireless Devices");
    internal static string Scanning => T("正在扫描…", "Scanning…");
    internal static string LoadingDevices => T("正在读取已连接设备…", "Reading connected devices…");
    internal static string NoDevices => T("没有已连接的外设", "No connected peripherals");
    internal static string NoDevicesShort => T("暂无已连接外设", "No connected peripherals");
    internal static string NoDevicesSubtitle => T("暂无外设", "No peripherals");
    internal static string ReadError => T("暂时无法读取设备", "Unable to read devices");
    internal static string ReadErrorSubtitle => T("读取异常", "Read error");
    internal static string Refreshing => T("正在刷新…", "Refreshing…");
    internal static string ReceiverOnly => T("仅检测到接收器", "Receiver only");

    internal static string FormatConnectedCount(int online) =>
        UseChinese ? $"{online} 台已连接" : online == 1 ? "1 connected" : $"{online} connected";

    internal static string FormatHoverOverflow(int hiddenCount) =>
        UseChinese
            ? $"另有 {hiddenCount} 台 · 点击托盘图标查看"
            : $"+{hiddenCount} more · Click tray icon";

    // Actions
    internal static string ActionRefresh => T("立即刷新", "Refresh now");
    internal static string ActionStartup => T("开机自动启动", "Launch at startup");
    internal static string ActionCopyDiagnostics => T("复制脱敏诊断信息", "Copy diagnostics");
    internal static string ActionDiagnosticsCopied => T("已复制诊断信息", "Diagnostics copied");
    internal static string ActionDiagnosticsFailed => T("复制诊断信息失败", "Failed to copy diagnostics");
    internal static string ActionCheckUpdates => T("检查更新", "Check for updates");
    internal static string ActionCheckingUpdates => T("正在检查更新…", "Checking for updates…");
    internal static string ActionExit => T("退出", "Exit");
    internal static string StartupLoadError => T("无法读取或保存开机启动设置", "Unable to read or save startup setting");
    internal static string StartupSaveError => T("无法保存开机启动设置。", "Unable to save launch-at-startup setting.");

    // Battery & sources
    internal static string BatteryCritical => T("电量极低", "Critical");
    internal static string BatteryLow => T("电量较低", "Low");
    internal static string BatteryMedium => T("电量中等", "Medium");
    internal static string BatteryHigh => T("电量充足", "High");
    internal static string BatteryHeadsetOffline => T("耳机离线", "Headset offline");
    internal static string BatteryUnknown => T("电量未知", "Unknown");

    internal static string SourceWindowsDevice => T("Windows 设备属性", "Windows device property");
    internal static string SourceBluetoothHfp => T("蓝牙免提（HFP）", "Bluetooth Hands-Free (HFP)");
    internal static string SourceBluetoothGatt => T("蓝牙低功耗电池服务（GATT）", "Bluetooth LE Battery Service (GATT)");
    internal static string SourceGameController => T("Windows 游戏控制器接口", "Windows Game Controller");
    internal static string SourceUsbHid => "USB HID";

    internal static string FormatReadingSource(string source) =>
        UseChinese ? $"读数来自{source}" : $"Reading from {source}";

    internal static string LocalizeDeviceName(string name)
    {
        if (UseChinese)
            return name;

        if (name.EndsWith(" 接收器", StringComparison.Ordinal))
            return $"{name[..^4]} Receiver";
        if (name.EndsWith(" 系列鼠标", StringComparison.Ordinal))
            return $"{name[..^5]} Series Mouse";
        return name;
    }

    internal static string LocalizeConnection(string connection)
    {
        if (UseChinese)
            return connection;

        return connection switch
        {
            "USB 接收器" => "USB Receiver",
            "蓝牙" => "Bluetooth",
            "Logi Bolt 接收器" => "Logi Bolt Receiver",
            "Logitech Unifying 接收器" => "Logitech Unifying Receiver",
            "Logitech Lightspeed 接收器" => "Logitech Lightspeed Receiver",
            "Razer 无线接收器" => "Razer Receiver",
            _ when connection.EndsWith(" 接收器", StringComparison.Ordinal) => $"{connection[..^4]} Receiver",
            _ => connection,
        };
    }

    internal static string FormatDeviceSubtitle(string connection, ReceiverLink? receiverStatus)
    {
        var localized = LocalizeConnection(connection);
        return receiverStatus switch
        {
            ReceiverLink.Offline => UseChinese ? $"{localized} · 离线" : $"{localized} · Offline",
            ReceiverLink.Unconfirmed => UseChinese ? $"{localized} · 未确认在线" : $"{localized} · Link unconfirmed",
            _ => localized,
        };
    }

    // First-launch guide
    internal static string WelcomeHeading => T("外设电量已启动", "Peripheral Battery is running");
    internal static string WelcomeBody => T(
        "在任务栏右下角找到电池图标，悬停可快速浏览全部设备电量，点击即可打开完整面板。\n" +
        "看不到图标时，点击「显示隐藏的图标」(^)。\n\n" +
        "以后也可以在托盘菜单里更改开机自动启动。",
        "Find the battery icon in the taskbar notification area. Hover to glance at all devices, or click to open the full panel.\n" +
        "If the icon is hidden, click \"Show hidden icons\" (^).\n\n" +
        "You can change launch-at-startup anytime in the tray menu.");
    internal static string WelcomeDoneButton => T("开始使用", "Get started");

    // Update checker
    internal static string UpdateDialogCaption => T("检查更新", "Check for Updates");
    internal static string UpdateAvailableHeading(string latest) =>
        UseChinese ? $"发现新版本 {latest}" : $"New version {latest} available";
    internal static string UpdateAvailableBody(string current, string latest) =>
        UseChinese
            ? $"当前版本：v{current}\n最新版本：{latest}\n\n点击下方按钮可在浏览器打开 GitHub Releases 页面下载最新版。"
            : $"Current version: v{current}\nLatest version: {latest}\n\nOpen the GitHub Releases page in your browser to download the latest build.";
    internal static string UpdateOpenRelease => T("前往下载", "Open release page");
    internal static string UpdateLater => T("稍后", "Later");
    internal static string UpdateUpToDateHeading => T("当前已是最新版本", "You're up to date");
    internal static string UpdateUpToDateBody(string current) =>
        UseChinese ? $"当前运行版本 v{current} 已是最新正式版本。" : $"Version v{current} is the latest release.";
    internal static string UpdateFailedHeading => T("暂时无法检查更新", "Unable to check for updates");
    internal static string UpdateFailedBody =>
        UseChinese
            ? "无法连接 GitHub Releases 获取最新版本信息，请稍后再试或直接访问发布页。"
            : "Could not reach GitHub Releases right now. Please try again later or open the releases page directly.";
    internal static string UpdateClose => T("确定", "OK");

    // Tooltip fallback (kept for unit tests / summary formatting)
    internal static string FormatTrayTooltip(IReadOnlyList<Peripheral>? devices)
    {
        const int maxLength = 63;
        if (devices is null)
            return TrayFallbackName;
        if (devices.Count == 0)
            return UseChinese ? "无线设备 — 没有已连接的外设" : "Wireless Devices — No connected peripherals";

        int onlineCount = TrayController.CountOnlinePeripherals(devices);
        Peripheral? withBattery = null;
        for (int i = 0; i < devices.Count; i++)
        {
            if (devices[i].Battery.HasValue)
            {
                withBattery = devices[i];
                break;
            }
        }

        string text = withBattery is not null
            ? onlineCount <= 1
                ? $"{withBattery.Name}: {withBattery.BatteryText}"
                : UseChinese
                    ? $"{withBattery.Name}: {withBattery.BatteryText}（共 {onlineCount} 台）"
                    : $"{withBattery.Name}: {withBattery.BatteryText} ({onlineCount} total)"
            : onlineCount > 0
                ? UseChinese
                    ? $"无线设备 — 已连接 {onlineCount} 台外设"
                    : $"Wireless Devices — {onlineCount} connected"
                : UseChinese
                    ? "无线设备 — 仅检测到接收器"
                    : "Wireless Devices — Receiver only";

        return text.Length <= maxLength ? text : text[..(maxLength - 1)] + "…";
    }
}
