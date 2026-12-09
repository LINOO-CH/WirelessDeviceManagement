using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Windows.Devices.Enumeration;
using Forms = System.Windows.Forms;

namespace WirelessDeviceManagement;

internal sealed class TrayController : Forms.ApplicationContext
{
    private const int PollIntervalMs = 15_000;
    private const int ConnectionDebounceMs = 250;
    private const string UsbSelector = "System.Devices.InterfaceClassGuid:=\"{A5DCBF10-6530-11D2-901F-00C04FB951ED}\" AND System.Devices.InterfaceEnabled:=System.StructuredQueryType.Boolean#True";

    private readonly FluentContextMenu menu = new()
    {
        Renderer = new DeviceMenuRenderer(),
        ShowItemToolTips = true,
        ShowImageMargin = false,
        ShowCheckMargin = false,
        DropShadowEnabled = true,
        Padding = new Forms.Padding(6, 6, 6, 6),
    };
    private readonly MenuHeaderItem headerItem = new("外设电量", "正在扫描…");
    private readonly ActionMenuItem refreshItem = new("立即刷新", "\uE72C");
    private readonly ActionMenuItem startupItem = new("开机自动启动", "\uE7B5");
    private readonly ActionMenuItem exitItem = new("退出", "\uE7E8");
    private readonly Forms.ToolStripSeparator optionsDivider = new() { Margin = new Forms.Padding(0, 4, 0, 4) };
    private readonly Forms.Timer refreshTimer = new();
    private readonly CancellationTokenSource shutdown = new();
    private readonly List<DeviceWatcher> connectionWatchers = [];
    private readonly Forms.NotifyIcon icon;
    private System.Drawing.Icon? currentTrayIcon;
    private IReadOnlyList<Peripheral>? displayedDevices;
    private Point? lastMenuAnchor;
    private Forms.ToolStripItem? lastClickedItem;
    private bool refreshing;
    private bool connectionChangedDuringRefresh;
    private volatile bool stopping;

    public TrayController() : this(PeripheralDiscovery.ReadAsync, LoginStartup.Initialize, LoginStartup.SetEnabled) { }

    internal TrayController(Func<CancellationToken, Task<IReadOnlyList<Peripheral>>> discover,
        Func<bool> initializeStartup, Action<bool> setStartup)
    {
        menu.Items.Add(headerItem);
        menu.Items.Add(new EmptyStateMenuItem("正在读取已连接设备…"));
        menu.Items.Add(optionsDivider);
        menu.Items.Add(refreshItem);
        menu.Items.Add(startupItem);
        menu.Items.Add(exitItem);

        menu.HandleCreated += (_, _) => ApplyMenuTheme();
        menu.Opening += (_, _) => ApplyMenuTheme();
        menu.MouseDown += (_, e) => lastClickedItem = menu.GetItemAt(e.Location);
        menu.ItemClicked += (_, e) => lastClickedItem = e.ClickedItem;
        menu.Closing += OnMenuClosing;
        refreshTimer.Tick += async (_, _) => await RefreshMenuAsync(discover);
        refreshItem.Click += (_, _) => RequestImmediateRefresh();
        exitItem.Click += (_, _) => ExitThread();

        currentTrayIcon = TrayIconFactory.Create(null);
        icon = new Forms.NotifyIcon
        {
            Icon = currentTrayIcon,
            Text = "无线设备",
        };
        icon.MouseUp += OnIconMouseUp;
        startupItem.Click += (_, _) => SetStartup(!startupItem.Checked, setStartup);

        try
        {
            startupItem.Checked = initializeStartup();
        }
        catch (Exception ex) when (IsSettingsError(ex))
        {
            startupItem.ToolTipText = "无法读取或保存开机启动设置";
        }

        icon.Visible = true;
        // Keep a native handle available for dispatching watcher events on the tray thread.
        _ = menu.Handle;
        ApplyMenuTheme();
        UsbBatteryReaders.ReadingUpdated += OnPassiveReadingUpdated;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        WatchConnections(PeripheralDiscovery.ConnectedBluetoothSelector(lowEnergy: false),
            DeviceInformationKind.AssociationEndpoint, PeripheralDiscovery.IsConnected);
        WatchConnections(PeripheralDiscovery.ConnectedBluetoothSelector(lowEnergy: true),
            DeviceInformationKind.AssociationEndpoint, PeripheralDiscovery.IsConnected);
        WatchConnections(UsbSelector, DeviceInformationKind.DeviceInterface, "System.Devices.InterfaceEnabled");
        ScheduleRefresh(1);
    }

    private async Task RefreshMenuAsync(Func<CancellationToken, Task<IReadOnlyList<Peripheral>>> discover)
    {
        if (stopping || refreshing)
            return;

        refreshTimer.Stop();
        refreshing = true;
        UpdateRefreshItemState(isRefreshing: true);
        var token = shutdown.Token;
        try
        {
            var devices = await Task.Run(() => discover(token), token);
            if (!stopping && (displayedDevices is null || !devices.SequenceEqual(displayedDevices)))
            {
                displayedDevices = devices;
                SetDeviceRows(devices, "没有已连接的外设");
                UpdateTrayAppearance(devices);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            displayedDevices = null;
            if (!stopping)
            {
                SetDeviceRows([], "暂时无法读取设备");
                UpdateTrayAppearance(null);
            }
        }
        finally
        {
            refreshing = false;
            if (!stopping)
            {
                UpdateRefreshItemState(isRefreshing: false);
                ScheduleRefresh(connectionChangedDuringRefresh ? ConnectionDebounceMs : PollIntervalMs);
                connectionChangedDuringRefresh = false;
            }
        }
    }

    private void WatchConnections(string selector, DeviceInformationKind kind, string statusProperty)
    {
        try
        {
            var watcher = DeviceInformation.CreateWatcher(selector, [statusProperty], kind);
            watcher.Added += OnDeviceAdded;
            watcher.Removed += OnDeviceRemoved;
            watcher.Updated += OnDeviceUpdated;
            watcher.Start();
            connectionWatchers.Add(watcher);
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
            // Polling still refreshes the menu if a connection watcher is unavailable.
        }
    }

    private void OnDeviceAdded(DeviceWatcher watcher, DeviceInformation _) => PostConnectionChange(watcher);

    private void OnDeviceRemoved(DeviceWatcher watcher, DeviceInformationUpdate _) => PostConnectionChange(watcher);

    private void OnDeviceUpdated(DeviceWatcher watcher, DeviceInformationUpdate update)
    {
        if (update.Properties.ContainsKey(PeripheralDiscovery.IsConnected) ||
            update.Properties.ContainsKey("System.Devices.InterfaceEnabled"))
            PostConnectionChange(watcher);
    }

    private void PostConnectionChange(DeviceWatcher watcher)
    {
        if (stopping || watcher.Status != DeviceWatcherStatus.EnumerationCompleted)
            return;

        PostUiAction(RequestConnectionRefresh);
    }

    private void OnPassiveReadingUpdated() => PostUiAction(RequestConnectionRefresh);

    private void OnUserPreferenceChanged(object? sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Color or UserPreferenceCategory.Accessibility)
        {
            PostUiAction(() =>
            {
                ApplyMenuTheme();
                UpdateTrayAppearance(displayedDevices);
            });
        }
    }

    private void ApplyMenuTheme()
    {
        if (stopping || menu.IsDisposed)
            return;

        var palette = TrayTheme.Current();
        menu.SyncWidthForDpi();
        menu.BackColor = palette.Surface;
        menu.ForeColor = palette.TextPrimary;
        if (menu.IsHandleCreated)
            TrayTheme.ApplyWindowFrame(menu.Handle, palette);
        menu.Invalidate();
    }

    private void PostUiAction(Action action)
    {
        if (stopping)
            return;

        try
        {
            menu.BeginInvoke(action);
        }
        catch (InvalidOperationException) when (stopping || !menu.IsHandleCreated) { }
        catch (ObjectDisposedException) when (stopping || menu.IsDisposed) { }
    }

    private void OnIconMouseUp(object? sender, Forms.MouseEventArgs e)
    {
        if (stopping || e.Button is not (Forms.MouseButtons.Left or Forms.MouseButtons.Right))
            return;

        ShowTrayMenu(Forms.Cursor.Position);
    }

    private void ShowTrayMenu(Point anchor)
    {
        lastMenuAnchor = anchor;
        ApplyMenuTheme();
        menu.PerformLayout();
        var size = menu.GetPreferredSize(Size.Empty);
        var workingArea = Forms.Screen.FromPoint(anchor).WorkingArea;
        var location = CalculateMenuPosition(anchor, size, workingArea, menu.DeviceDpi);
        SetForegroundWindow(menu.Handle);
        menu.Show(location);
    }

    private void OnMenuClosing(object? sender, Forms.ToolStripDropDownClosingEventArgs e)
    {
        var clicked = lastClickedItem ?? menu.Items.Cast<Forms.ToolStripItem>().FirstOrDefault(item => item.Selected || item.Pressed);
        lastClickedItem = null;
        if (e.CloseReason == Forms.ToolStripDropDownCloseReason.ItemClicked &&
            ShouldKeepMenuOpen(clicked))
        {
            e.Cancel = true;
        }
    }

    internal bool ShouldKeepMenuOpen(Forms.ToolStripItem? clickedItem) =>
        clickedItem is DeviceMenuItem || clickedItem == refreshItem || clickedItem == startupItem;

    internal static Point CalculateMenuPosition(Point anchor, Size menuSize, Rectangle workingArea, int dpi)
    {
        int margin = TrayTheme.Scale(8, dpi);
        int minX = workingArea.Left + margin;
        int maxX = Math.Max(minX, workingArea.Right - menuSize.Width - margin);
        int x = Math.Clamp(anchor.X - menuSize.Width / 2, minX, maxX);

        int minY = workingArea.Top + margin;
        int maxY = Math.Max(minY, workingArea.Bottom - menuSize.Height - margin);
        bool openAbove = anchor.Y >= workingArea.Bottom || anchor.Y > workingArea.Top + workingArea.Height / 2;
        int rawY = openAbove
            ? Math.Min(anchor.Y, workingArea.Bottom) - margin - menuSize.Height
            : Math.Max(anchor.Y, workingArea.Top) + margin;
        int y = Math.Clamp(rawY, minY, maxY);

        return new Point(x, y);
    }

    private void RepositionOpenMenu()
    {
        if (!menu.Visible || lastMenuAnchor is not Point anchor)
            return;
        var workingArea = Forms.Screen.FromPoint(anchor).WorkingArea;
        menu.Location = CalculateMenuPosition(anchor, menu.Size, workingArea, menu.DeviceDpi);
    }

    private void RequestConnectionRefresh()
    {
        if (stopping)
            return;
        if (refreshing)
            connectionChangedDuringRefresh = true;
        else
            ScheduleRefresh(ConnectionDebounceMs);
    }

    private void RequestImmediateRefresh()
    {
        if (stopping)
            return;
        if (refreshing)
            connectionChangedDuringRefresh = true;
        else
            ScheduleRefresh(1);
    }

    private void UpdateRefreshItemState(bool isRefreshing)
    {
        refreshItem.Enabled = !isRefreshing;
        refreshItem.Text = isRefreshing ? "正在刷新…" : "立即刷新";
        UpdateHeaderSubtitle(isRefreshing);
        menu.Invalidate();
    }

    internal static int CountOnlinePeripherals(IReadOnlyList<Peripheral> devices) =>
        devices.Count(device => device.ReceiverStatus is null);

    internal static string FormatHeaderSubtitle(IReadOnlyList<Peripheral>? devices, bool isRefreshing)
    {
        if (isRefreshing)
            return "正在刷新…";
        if (devices is null)
            return "读取异常";
        if (devices.Count == 0)
            return "暂无外设";

        int online = CountOnlinePeripherals(devices);
        return online > 0 ? $"{online} 台已连接" : "仅检测到接收器";
    }

    private void UpdateHeaderSubtitle(bool isRefreshing) =>
        headerItem.SetSubtitle(FormatHeaderSubtitle(displayedDevices, isRefreshing));

    private void UpdateTrayAppearance(IReadOnlyList<Peripheral>? devices)
    {
        if (stopping)
            return;

        icon.Text = FormatTrayTooltip(devices);
        var nextIcon = TrayIconFactory.Create(devices);
        var previous = currentTrayIcon;
        currentTrayIcon = nextIcon;
        icon.Icon = nextIcon;
        previous?.Dispose();
    }

    internal static string FormatTrayTooltip(IReadOnlyList<Peripheral>? devices)
    {
        const int maxLength = 63;
        if (devices is null)
            return "无线设备";
        if (devices.Count == 0)
            return "无线设备 — 没有已连接的外设";

        int onlineCount = CountOnlinePeripherals(devices);
        var withBattery = devices.FirstOrDefault(device => device.Battery.HasValue);
        string text = withBattery is not null
            ? onlineCount <= 1
                ? $"{withBattery.Name}: {withBattery.BatteryText}"
                : $"{withBattery.Name}: {withBattery.BatteryText}（共 {onlineCount} 台）"
            : onlineCount > 0
                ? $"无线设备 — 已连接 {onlineCount} 台外设"
                : "无线设备 — 仅检测到接收器";

        return text.Length <= maxLength ? text : text[..(maxLength - 1)] + "…";
    }

    private void ScheduleRefresh(int interval)
    {
        refreshTimer.Stop();
        refreshTimer.Interval = interval;
        refreshTimer.Start();
    }

    private void SetDeviceRows(IReadOnlyList<Peripheral> devices, string emptyText)
    {
        menu.SuspendLayout();
        try
        {
            while (menu.Items.Count > 1 && menu.Items[1] != optionsDivider)
            {
                var item = menu.Items[1];
                menu.Items.RemoveAt(1);
                item.Dispose();
            }

            if (devices.Count == 0)
                menu.Items.Insert(1, new EmptyStateMenuItem(emptyText));
            else
                for (int index = 0; index < devices.Count; index++)
                    menu.Items.Insert(1 + index, new DeviceMenuItem(devices[index]));

            UpdateHeaderSubtitle(refreshing);
        }
        finally
        {
            menu.ResumeLayout(performLayout: true);
            RepositionOpenMenu();
        }
    }

    private void SetStartup(bool enabled, Action<bool> setStartup)
    {
        try
        {
            setStartup(enabled);
            startupItem.Checked = enabled;
            startupItem.ToolTipText = "";
        }
        catch (Exception ex) when (IsSettingsError(ex))
        {
            Forms.MessageBox.Show("无法保存开机启动设置。", "无线设备", Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Warning);
        }
    }

    private static bool IsSettingsError(Exception ex) =>
        ex is UnauthorizedAccessException or IOException or SecurityException or InvalidOperationException;

    protected override void Dispose(bool disposing)
    {
        if (disposing && !stopping)
        {
            stopping = true;
            UsbBatteryReaders.ReadingUpdated -= OnPassiveReadingUpdated;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            UsbBatteryReaders.StopBackgroundListeners();
            refreshTimer.Dispose();
            shutdown.Cancel();
            shutdown.Dispose();
            foreach (var watcher in connectionWatchers)
            {
                watcher.Added -= OnDeviceAdded;
                watcher.Removed -= OnDeviceRemoved;
                watcher.Updated -= OnDeviceUpdated;
                if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
                    watcher.Stop();
            }
            icon.MouseUp -= OnIconMouseUp;
            icon.Visible = false;
            icon.Dispose();
            currentTrayIcon?.Dispose();
            currentTrayIcon = null;
            menu.Dispose();
        }
        base.Dispose(disposing);
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr window);
}
