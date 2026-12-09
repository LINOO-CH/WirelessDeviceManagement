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
    internal const int HoverShowDelayMs = 200;
    internal const int HoverPollIntervalMs = 50;
    internal const int HoverLeaveGraceMs = 90;
    private const int VkEscape = 0x1B;
    private const string UsbSelector = "System.Devices.InterfaceClassGuid:=\"{A5DCBF10-6530-11D2-901F-00C04FB951ED}\" AND System.Devices.InterfaceEnabled:=System.StructuredQueryType.Boolean#True";

    internal enum HoverDecision { KeepWaiting, Show, KeepVisible, Hide }

    private readonly FluentContextMenu menu = new()
    {
        Renderer = new DeviceMenuRenderer(),
        ShowItemToolTips = true,
        ShowImageMargin = false,
        ShowCheckMargin = false,
        DropShadowEnabled = true,
        Padding = new Forms.Padding(6, 6, 6, 6),
    };
    private readonly MenuHeaderItem headerItem = new(AppStrings.AppTitle, AppStrings.Scanning);
    private readonly ActionMenuItem refreshItem = new(AppStrings.ActionRefresh, "\uE72C");
    private readonly ActionMenuItem startupItem = new(AppStrings.ActionStartup, "\uE7B5");
    private readonly ActionMenuItem diagnosticsItem = new(AppStrings.ActionCopyDiagnostics, "\uE8C8");
    private readonly ActionMenuItem updateItem = new(AppStrings.ActionCheckUpdates, "\uE895");
    private readonly ActionMenuItem exitItem = new(AppStrings.ActionExit, "\uE7E8");
    private readonly Forms.ToolStripSeparator optionsDivider = new() { Margin = new Forms.Padding(0, 4, 0, 4) };
    private readonly Forms.Timer refreshTimer = new();
    private readonly Forms.Timer hoverTimer = new() { Interval = HoverPollIntervalMs };
    private readonly Forms.Timer diagnosticsResetTimer = new() { Interval = 2_500 };
    private readonly TrayHoverPopup hoverPopup = new();
    private readonly CancellationTokenSource shutdown = new();
    private readonly List<DeviceWatcher> connectionWatchers = [];
    private readonly Forms.NotifyIcon icon;
    private EventWaitHandle? activationEvent;
    private RegisteredWaitHandle? activationWaitHandle;
    private System.Drawing.Icon? currentTrayIcon;
    private IReadOnlyList<Peripheral>? displayedDevices;
    private Point? lastMenuAnchor;
    private Forms.ToolStripItem? lastClickedItem;
    private bool trackingHover;
    private long hoverEnterTick;
    private long? hoverLeaveTick;
    private Point lastTrayHoverPoint;
    private bool refreshing;
    private bool copyingDiagnostics;
    private bool checkingUpdates;
    private bool connectionChangedDuringRefresh;
    private volatile bool stopping;

    public TrayController() : this(PeripheralDiscovery.ReadAsync, LoginStartup.Initialize, LoginStartup.SetEnabled,
        FirstLaunchSettings.TryMarkShown, Program.ActivationEventName) { }

    internal TrayController(Func<CancellationToken, Task<IReadOnlyList<Peripheral>>> discover,
        Func<bool> initializeStartup, Action<bool> setStartup, Func<bool>? tryMarkWelcomeShown = null,
        string? activationEventName = null)
    {
        menu.Items.Add(headerItem);
        menu.Items.Add(new EmptyStateMenuItem(AppStrings.LoadingDevices));
        menu.Items.Add(optionsDivider);
        menu.Items.Add(refreshItem);
        menu.Items.Add(startupItem);
        menu.Items.Add(diagnosticsItem);
        menu.Items.Add(updateItem);
        menu.Items.Add(exitItem);

        menu.HandleCreated += (_, _) => ApplyMenuTheme();
        menu.Opening += (_, _) =>
        {
            HideHoverPopup();
            ApplyMenuTheme();
        };
        menu.MouseDown += (_, e) => lastClickedItem = menu.GetItemAt(e.Location);
        menu.ItemClicked += (_, e) => lastClickedItem = e.ClickedItem;
        menu.Closing += OnMenuClosing;
        refreshTimer.Tick += async (_, _) => await RefreshMenuAsync(discover);
        hoverTimer.Tick += OnHoverTimerTick;
        diagnosticsResetTimer.Tick += (_, _) => ResetDiagnosticsLabel();
        refreshItem.Click += (_, _) => RequestImmediateRefresh();
        diagnosticsItem.Click += async (_, _) => await CopyDiagnosticsAsync();
        updateItem.Click += async (_, _) => await CheckUpdatesAsync();
        exitItem.Click += (_, _) => ExitThread();

        currentTrayIcon = TrayIconFactory.Create(null);
        icon = new Forms.NotifyIcon
        {
            Icon = currentTrayIcon,
            Text = "",
        };
        icon.MouseMove += OnIconMouseMove;
        icon.MouseDown += OnIconMouseDown;
        icon.MouseUp += OnIconMouseUp;
        startupItem.Click += (_, _) => SetStartup(!startupItem.Checked, setStartup);

        bool startupSettingsReady = false;
        try
        {
            startupItem.Checked = initializeStartup();
            startupSettingsReady = true;
        }
        catch (Exception ex) when (IsSettingsError(ex))
        {
            startupItem.ToolTipText = AppStrings.StartupLoadError;
        }

        icon.Visible = true;
        // Keep a native handle available for dispatching watcher events on the tray thread.
        _ = menu.Handle;
        ApplyMenuTheme();
        RegisterActivationListener(activationEventName);
        UsbBatteryReaders.ReadingUpdated += OnPassiveReadingUpdated;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        WatchConnections(PeripheralDiscovery.ConnectedBluetoothSelector(lowEnergy: false),
            DeviceInformationKind.AssociationEndpoint, PeripheralDiscovery.IsConnected);
        WatchConnections(PeripheralDiscovery.ConnectedBluetoothSelector(lowEnergy: true),
            DeviceInformationKind.AssociationEndpoint, PeripheralDiscovery.IsConnected);
        WatchConnections(UsbSelector, DeviceInformationKind.DeviceInterface, "System.Devices.InterfaceEnabled");
        ScheduleRefresh(1);
        if (startupSettingsReady && tryMarkWelcomeShown is not null)
        {
            PostUiAction(() =>
            {
                if (!stopping &&
                    StartupGuide.OfferStartupOptIn(startupItem.Checked, tryMarkWelcomeShown, StartupGuide.Prompt) &&
                    !stopping)
                {
                    SetStartup(true, setStartup);
                }
            });
        }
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
                SetDeviceRows(devices, AppStrings.NoDevices);
                UpdateTrayAppearance(devices);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            displayedDevices = null;
            if (!stopping)
            {
                SetDeviceRows([], AppStrings.ReadError);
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
        else if (e.Category == UserPreferenceCategory.Desktop)
        {
            PostUiAction(() => hoverPopup.UpdateDevices(displayedDevices));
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
        hoverPopup.ApplyTheme();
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

    private void OnIconMouseMove(object? sender, Forms.MouseEventArgs e)
    {
        if (stopping || menu.Visible)
        {
            HideHoverPopup();
            return;
        }

        long now = Environment.TickCount64;
        lastTrayHoverPoint = Forms.Cursor.Position;
        hoverLeaveTick = null;

        if (!trackingHover)
        {
            trackingHover = true;
            hoverEnterTick = now;
            hoverTimer.Start();
        }
    }

    private void OnIconMouseDown(object? sender, Forms.MouseEventArgs e) => HideHoverPopup();

    private void OnIconMouseUp(object? sender, Forms.MouseEventArgs e)
    {
        if (stopping || e.Button is not (Forms.MouseButtons.Left or Forms.MouseButtons.Right))
            return;

        HideHoverPopup();
        ShowTrayMenu(Forms.Cursor.Position);
    }

    private void OnHoverTimerTick(object? sender, EventArgs e)
    {
        if (stopping || menu.Visible || (hoverPopup.Visible && (GetAsyncKeyState(VkEscape) & 0x8000) != 0))
        {
            HideHoverPopup();
            return;
        }

        switch (EvaluateHoverState(hoverPopup.Visible, Forms.Cursor.Position, lastTrayHoverPoint,
            hoverEnterTick, Environment.TickCount64, ref hoverLeaveTick))
        {
            case HoverDecision.Show:
                hoverPopup.ShowAt(lastTrayHoverPoint, displayedDevices);
                break;
            case HoverDecision.Hide:
                HideHoverPopup();
                break;
        }
    }

    internal static HoverDecision EvaluateHoverState(
        bool isVisible,
        Point currentCursor,
        Point lastTrayPoint,
        long hoverEnterTick,
        long nowTick,
        ref long? hoverLeaveTick)
    {
        bool cursorMoved = currentCursor != lastTrayPoint;
        if (cursorMoved)
        {
            int dx = Math.Abs(currentCursor.X - lastTrayPoint.X);
            int dy = Math.Abs(currentCursor.Y - lastTrayPoint.Y);
            long leaveTick = hoverLeaveTick ?? nowTick;
            hoverLeaveTick = leaveTick;
            if (nowTick - leaveTick >= HoverLeaveGraceMs || dx > 48 || dy > 48)
                return HoverDecision.Hide;
            return isVisible ? HoverDecision.KeepVisible : HoverDecision.KeepWaiting;
        }

        hoverLeaveTick = null;
        if (isVisible)
            return HoverDecision.KeepVisible;

        return nowTick - hoverEnterTick >= HoverShowDelayMs
            ? HoverDecision.Show
            : HoverDecision.KeepWaiting;
    }

    private void HideHoverPopup()
    {
        trackingHover = false;
        hoverLeaveTick = null;
        hoverTimer.Stop();
        hoverPopup.HidePopup();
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
        clickedItem is DeviceMenuItem ||
        clickedItem == refreshItem ||
        clickedItem == startupItem ||
        clickedItem == diagnosticsItem ||
        clickedItem == updateItem;

    private void RegisterActivationListener(string? eventName)
    {
        if (string.IsNullOrWhiteSpace(eventName))
            return;

        try
        {
            activationEvent = new EventWaitHandle(false, EventResetMode.AutoReset, eventName);
            activationWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                activationEvent,
                (_, _) => PostUiAction(ShowTrayMenuFromActivation),
                null,
                Timeout.Infinite,
                executeOnlyOnce: false);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SecurityException)
        {
            activationEvent?.Dispose();
            activationEvent = null;
        }
    }

    private void ShowTrayMenuFromActivation()
    {
        if (stopping)
            return;

        HideHoverPopup();
        var workingArea = Forms.Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1040);
        ShowTrayMenu(CalculateActivationAnchor(workingArea, menu.DeviceDpi));
    }

    internal static Point CalculateActivationAnchor(Rectangle workingArea, int dpi) =>
        new(workingArea.Right - TrayTheme.Scale(36, dpi), workingArea.Bottom + TrayTheme.Scale(4, dpi));

    private async Task CopyDiagnosticsAsync()
    {
        if (stopping || copyingDiagnostics)
            return;

        copyingDiagnostics = true;
        diagnosticsResetTimer.Stop();
        diagnosticsItem.Enabled = false;
        menu.Invalidate();
        try
        {
            var snapshot = displayedDevices;
            var report = await Task.Run(() => DiagnosticExporter.CollectAndBuildReport(snapshot), shutdown.Token);
            if (stopping)
                return;

            Forms.Clipboard.SetText(report);
            diagnosticsItem.Text = AppStrings.ActionDiagnosticsCopied;
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }
        catch (Exception)
        {
            if (!stopping)
                diagnosticsItem.Text = AppStrings.ActionDiagnosticsFailed;
        }
        finally
        {
            copyingDiagnostics = false;
            if (!stopping)
            {
                diagnosticsItem.Enabled = true;
                menu.Invalidate();
                diagnosticsResetTimer.Start();
            }
        }
    }

    private void ResetDiagnosticsLabel()
    {
        diagnosticsResetTimer.Stop();
        if (stopping)
            return;

        diagnosticsItem.Text = AppStrings.ActionCopyDiagnostics;
        menu.Invalidate();
    }

    private async Task CheckUpdatesAsync()
    {
        if (stopping || checkingUpdates)
            return;

        checkingUpdates = true;
        updateItem.Enabled = false;
        updateItem.Text = AppStrings.ActionCheckingUpdates;
        menu.Invalidate();
        UpdateChecker.UpdateCheckResult? result = null;
        try
        {
            result = await UpdateChecker.CheckLatestAsync(shutdown.Token);
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }
        finally
        {
            checkingUpdates = false;
            if (!stopping)
            {
                updateItem.Enabled = true;
                updateItem.Text = AppStrings.ActionCheckUpdates;
                menu.Invalidate();
            }
        }

        if (!stopping && result is not null)
        {
            menu.Close();
            UpdateChecker.ShowResultDialog(result);
        }
    }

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
        refreshItem.Text = isRefreshing ? AppStrings.Refreshing : AppStrings.ActionRefresh;
        UpdateHeaderSubtitle(isRefreshing);
        menu.Invalidate();
    }

    internal static int CountOnlinePeripherals(IReadOnlyList<Peripheral> devices) =>
        devices.Count(device => device.ReceiverStatus is null);

    internal static string FormatHeaderSubtitle(IReadOnlyList<Peripheral>? devices, bool isRefreshing)
    {
        if (isRefreshing)
            return AppStrings.Refreshing;
        if (devices is null)
            return AppStrings.ReadErrorSubtitle;
        if (devices.Count == 0)
            return AppStrings.NoDevicesSubtitle;

        int online = CountOnlinePeripherals(devices);
        return online > 0 ? AppStrings.FormatConnectedCount(online) : AppStrings.ReceiverOnly;
    }

    private void UpdateHeaderSubtitle(bool isRefreshing) =>
        headerItem.SetSubtitle(FormatHeaderSubtitle(displayedDevices, isRefreshing));

    private void UpdateTrayAppearance(IReadOnlyList<Peripheral>? devices)
    {
        if (stopping)
            return;

        icon.Text = "";
        var nextIcon = TrayIconFactory.Create(devices);
        var previous = currentTrayIcon;
        currentTrayIcon = nextIcon;
        icon.Icon = nextIcon;
        previous?.Dispose();
        hoverPopup.UpdateDevices(devices);
    }

    internal static string FormatTrayTooltip(IReadOnlyList<Peripheral>? devices) =>
        AppStrings.FormatTrayTooltip(devices);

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
        if (stopping)
            return;

        try
        {
            setStartup(enabled);
            startupItem.Checked = enabled;
            startupItem.ToolTipText = "";
        }
        catch (Exception ex) when (IsSettingsError(ex))
        {
            Forms.MessageBox.Show(AppStrings.StartupSaveError, AppStrings.TrayFallbackName, Forms.MessageBoxButtons.OK, Forms.MessageBoxIcon.Warning);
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
            HideHoverPopup();
            activationWaitHandle?.Unregister(null);
            activationWaitHandle = null;
            activationEvent?.Dispose();
            activationEvent = null;
            diagnosticsResetTimer.Dispose();
            hoverTimer.Dispose();
            hoverPopup.Dispose();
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
            icon.MouseMove -= OnIconMouseMove;
            icon.MouseDown -= OnIconMouseDown;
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

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern short GetAsyncKeyState(int vKey);
}
