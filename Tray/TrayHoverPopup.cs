using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WirelessDeviceManagement;

internal sealed class TrayHoverPopup : Form
{
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExTopMost = 0x00000008;
    private const int WsExTransparent = 0x00000020;
    private const int CsDropShadow = 0x00020000;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const int VerticalPadding = 7;
    private const int RowHeight = 30;
    private const int RowGap = 2;
    private static readonly IntPtr HwndTopMost = new(-1);

    private IReadOnlyList<Peripheral>? currentDevices;
    private Point? lastAnchor;

    public TrayHoverPopup()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        DoubleBuffered = true;
        AutoScaleMode = AutoScaleMode.None;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WsExNoActivate | WsExToolWindow | WsExTopMost | WsExTransparent;
            cp.ClassStyle |= CsDropShadow;
            return cp;
        }
    }

    internal void ApplyTheme()
    {
        if (IsDisposed)
            return;

        var palette = TrayTheme.Current();
        BackColor = palette.Surface;
        if (IsHandleCreated)
            TrayTheme.ApplyWindowFrame(Handle, palette);
        if (Visible)
            Invalidate();
    }

    internal void ShowAt(Point anchor, IReadOnlyList<Peripheral>? devices)
    {
        if (IsDisposed)
            return;

        currentDevices = devices;
        lastAnchor = anchor;
        // Place the hidden window on the target monitor before reading its DPI.
        if (!Visible)
            Bounds = new Rectangle(anchor, new Size(1, 1));
        _ = Handle;
        ApplyTheme();

        PositionPopup(anchor);
        if (!Visible)
        {
            Show();
            SetWindowPos(Handle, HwndTopMost, 0, 0, 0, 0, SwpNoActivate | SwpNoMove | SwpNoSize);
        }
        Invalidate();
        Update();
    }

    internal void UpdateDevices(IReadOnlyList<Peripheral>? devices)
    {
        if (IsDisposed)
            return;

        currentDevices = devices;
        if (!Visible || lastAnchor is not Point anchor)
            return;

        PositionPopup(anchor);
        Invalidate();
    }

    private void PositionPopup(Point anchor)
    {
        int dpi = DeviceDpi;
        var workingArea = Screen.FromPoint(anchor).WorkingArea;
        var bounds = CalculateBounds(anchor, currentDevices, workingArea, dpi);
        SetWindowPos(Handle, HwndTopMost, bounds.X, bounds.Y, bounds.Width, bounds.Height, SwpNoActivate);
    }

    internal void HidePopup()
    {
        if (!IsDisposed && Visible)
            Hide();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyTheme();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        UpdateDevices(currentDevices);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var palette = TrayTheme.Current();
        RenderContent(e.Graphics, ClientSize, currentDevices, palette, DeviceDpi);
    }

    private static Size CalculatePreferredSize(IReadOnlyList<Peripheral>? devices, int dpi, Size available)
    {
        int padX = TrayTheme.Scale(10, dpi);
        int padY = TrayTheme.Scale(VerticalPadding, dpi);
        const TextFormatFlags measureFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        if (devices is null || devices.Count == 0)
        {
            string message = devices is null ? AppStrings.Scanning : AppStrings.NoDevicesShort;
            int iconSize = TrayTheme.Scale(15, dpi);
            int gap = TrayTheme.Scale(8, dpi);
            using var statusFont = TrayTheme.CreateUiFont(8.5f, dpi: dpi);
            int textWidth = TextRenderer.MeasureText(message, statusFont, Size.Empty, measureFlags).Width;
            int width = Math.Max(TrayTheme.Scale(132, dpi), padX + iconSize + gap + textWidth + padX);
            return new Size(Math.Min(width, available.Width), Math.Min(TrayTheme.Scale(36, dpi), available.Height));
        }

        int badgeSize = TrayTheme.Scale(22, dpi);
        int middleGap = TrayTheme.Scale(12, dpi);
        int iconTextGap = TrayTheme.Scale(7, dpi);
        int batteryIconWidth = TrayTheme.Scale(24, dpi);
        int rowHeight = TrayTheme.Scale(RowHeight, dpi);
        int rowGap = TrayTheme.Scale(RowGap, dpi);

        using var batteryFont = TrayTheme.CreateUiFont(9f, FontStyle.Bold, dpi);
        using var unknownFont = TrayTheme.CreateUiFont(8.5f, dpi: dpi);

        int visibleCount = CalculateVisibleDeviceCount(devices.Count, available.Height, dpi);
        int maxBatteryWidth = 0;
        for (int i = 0; i < visibleCount; i++)
        {
            var device = devices[i];
            string label = FormatBatteryLabel(device);
            var font = device.Battery.HasValue ? batteryFont : unknownFont;
            int w = TextRenderer.MeasureText(label, font, Size.Empty, measureFlags).Width;
            if (w > maxBatteryWidth)
                maxBatteryWidth = w;
        }

        int totalWidth = Math.Max(
            TrayTheme.Scale(124, dpi),
            padX + badgeSize + middleGap + maxBatteryWidth + iconTextGap + batteryIconWidth + padX);
        int rows = visibleCount;
        if (visibleCount < devices.Count)
        {
            string overflow = OverflowText(devices.Count - visibleCount);
            int footerWidth = TextRenderer.MeasureText(overflow, unknownFont, Size.Empty, measureFlags).Width;
            totalWidth = Math.Max(totalWidth, padX * 2 + footerWidth);
            rows++;
        }
        int totalHeight = padY * 2 + rows * rowHeight + (rows - 1) * rowGap;
        return new Size(Math.Min(totalWidth, available.Width), Math.Min(totalHeight, available.Height));
    }

    internal static int CalculateVisibleDeviceCount(int deviceCount, int height, int dpi)
    {
        int padY = TrayTheme.Scale(VerticalPadding, dpi);
        int rowHeight = TrayTheme.Scale(RowHeight, dpi);
        int rowGap = TrayTheme.Scale(RowGap, dpi);
        int rows = (height - padY * 2 + rowGap) / (rowHeight + rowGap);
        return deviceCount <= rows ? deviceCount : Math.Max(0, rows - 1);
    }

    private static Rectangle GetPopupArea(Rectangle workingArea, int dpi)
    {
        int margin = TrayTheme.Scale(8, dpi);
        return Rectangle.Inflate(workingArea,
            -Math.Min(margin, Math.Max(0, (workingArea.Width - 1) / 2)),
            -Math.Min(margin, Math.Max(0, (workingArea.Height - 1) / 2)));
    }

    internal static Rectangle CalculateBounds(Point anchor, IReadOnlyList<Peripheral>? devices, Rectangle workingArea, int dpi)
    {
        var area = GetPopupArea(workingArea, dpi);
        if (area.Width <= 0 || area.Height <= 0)
            return Rectangle.Empty;

        bool openAbove = anchor.Y > workingArea.Top + workingArea.Height / 2;
        int clearance = TrayTheme.Scale(18, dpi);
        bool anchorInside = workingArea.Contains(anchor);
        int edge = openAbove ? anchor.Y - clearance : anchor.Y + clearance;
        if (anchorInside)
        {
            // Leave the tray icon accessible when it is inside an overflow flyout.
            area = openAbove
                ? Rectangle.FromLTRB(area.Left, area.Top, area.Right, Math.Clamp(edge, area.Top + 1, area.Bottom))
                : Rectangle.FromLTRB(area.Left, Math.Clamp(edge, area.Top, area.Bottom - 1), area.Right, area.Bottom);
        }

        var size = CalculatePreferredSize(devices, dpi, area.Size);
        int x = Math.Clamp(anchor.X - size.Width / 2, area.Left, area.Right - size.Width);
        int y = openAbove ? area.Bottom - size.Height : area.Top;
        if (!anchorInside && anchor.Y > workingArea.Top && anchor.Y < workingArea.Bottom)
            y = Math.Clamp(openAbove ? edge - size.Height : edge, area.Top, area.Bottom - size.Height);
        return new Rectangle(new Point(x, y), size);
    }

    internal static void RenderContent(Graphics g, Size surfaceSize, IReadOnlyList<Peripheral>? devices, TrayPalette palette, int dpi)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        using (var bgBrush = new SolidBrush(palette.Surface))
            g.FillRectangle(bgBrush, new Rectangle(Point.Empty, surfaceSize));
        using (var borderPen = new Pen(palette.Border))
            g.DrawRectangle(borderPen, new Rectangle(0, 0, Math.Max(0, surfaceSize.Width - 1), Math.Max(0, surfaceSize.Height - 1)));

        int padX = TrayTheme.Scale(10, dpi);
        int padY = TrayTheme.Scale(VerticalPadding, dpi);
        const TextFormatFlags textFlags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

        if (devices is null || devices.Count == 0)
        {
            string message = devices is null ? AppStrings.Scanning : AppStrings.NoDevicesShort;
            int iconSize = TrayTheme.Scale(15, dpi);
            int gap = TrayTheme.Scale(8, dpi);
            var iconRect = new RectangleF(padX, (surfaceSize.Height - iconSize) / 2f, iconSize, iconSize);
            using var glyphFont = TrayTheme.CreateGlyphFont(TrayTheme.Scale(13, dpi));
            TrayTheme.DrawGlyph(g, "\uE702", glyphFont, palette.TextSecondary, iconRect);

            using var statusFont = TrayTheme.CreateUiFont(8.5f, dpi: dpi);
            int textLeft = padX + iconSize + gap;
            var textRect = new Rectangle(textLeft, 0, Math.Max(0, surfaceSize.Width - textLeft - padX), surfaceSize.Height);
            TextRenderer.DrawText(g, message, statusFont, textRect, palette.TextSecondary, textFlags | TextFormatFlags.Left);
            g.Restore(state);
            return;
        }

        int badgeSize = TrayTheme.Scale(22, dpi);
        int badgeRadius = TrayTheme.Scale(6, dpi);
        int rowHeight = TrayTheme.Scale(RowHeight, dpi);
        int rowGap = TrayTheme.Scale(RowGap, dpi);
        int batteryIconWidth = TrayTheme.Scale(24, dpi);
        int batteryIconHeight = TrayTheme.Scale(12, dpi);
        int iconTextGap = TrayTheme.Scale(7, dpi);

        using var badgeBrush = new SolidBrush(palette.IconBadge);
        using var deviceGlyphFont = TrayTheme.CreateGlyphFont(TrayTheme.Scale(13, dpi));
        using var batteryFont = TrayTheme.CreateUiFont(9f, FontStyle.Bold, dpi);
        using var unknownFont = TrayTheme.CreateUiFont(8.5f, dpi: dpi);

        int visibleCount = CalculateVisibleDeviceCount(devices.Count, surfaceSize.Height, dpi);
        for (int i = 0; i < visibleCount; i++)
        {
            var device = devices[i];
            int rowTop = padY + i * (rowHeight + rowGap);

            var badgeRect = new RectangleF(padX, rowTop + (rowHeight - badgeSize) / 2f, badgeSize, badgeSize);
            using (var badgePath = TrayTheme.CreateRoundedRect(badgeRect, badgeRadius))
                g.FillPath(badgeBrush, badgePath);

            TrayTheme.DrawGlyph(g, TrayTheme.DeviceGlyph(device.Kind), deviceGlyphFont, palette.TextPrimary, badgeRect);

            var accent = TrayTheme.BatteryColor(device, palette);
            float batteryX = surfaceSize.Width - padX - batteryIconWidth;
            float batteryY = rowTop + (rowHeight - batteryIconHeight) / 2f;
            TrayTheme.DrawBatterySymbol(g, new RectangleF(batteryX, batteryY, batteryIconWidth, batteryIconHeight),
                device, accent, palette, dpi);

            string label = FormatBatteryLabel(device);
            var activeFont = device.Battery.HasValue ? batteryFont : unknownFont;
            int valueLeft = (int)Math.Ceiling(badgeRect.Right) + TrayTheme.Scale(8, dpi);
            int valueRight = (int)Math.Floor(batteryX) - iconTextGap;
            var valueRect = new Rectangle(valueLeft, rowTop, Math.Max(0, valueRight - valueLeft), rowHeight);
            TextRenderer.DrawText(g, label, activeFont, valueRect, accent, textFlags | TextFormatFlags.Right);
        }

        if (visibleCount < devices.Count)
        {
            int top = Math.Min(padY + visibleCount * (rowHeight + rowGap), Math.Max(0, surfaceSize.Height - rowHeight));
            var footer = new Rectangle(padX, top, Math.Max(0, surfaceSize.Width - padX * 2), Math.Min(rowHeight, surfaceSize.Height));
            TextRenderer.DrawText(g, OverflowText(devices.Count - visibleCount), unknownFont, footer, palette.TextSecondary,
                textFlags | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
        }

        g.Restore(state);
    }

    private static string OverflowText(int hiddenCount) => AppStrings.FormatHoverOverflow(hiddenCount);

    internal static string FormatBatteryLabel(Peripheral device) =>
        device.Battery is int pct && !device.HasBatteryLevelOnly
            ? $"{pct}%"
            : device.BatteryText;

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
}
