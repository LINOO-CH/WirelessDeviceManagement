using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace WirelessDeviceManagement;

internal sealed class FluentContextMenu : ContextMenuStrip
{
    internal const int BaseWidth = 340;

    public FluentContextMenu()
    {
        SyncWidthForDpi();
    }

    internal int TargetWidth => TrayTheme.Scale(BaseWidth, DeviceDpi);

    internal void SyncWidthForDpi()
    {
        int width = TargetWidth;
        if (MinimumSize.Width != width || MaximumSize.Width != width)
        {
            MinimumSize = new Size(width, 0);
            MaximumSize = new Size(width, 0);
        }
    }

    public override Size GetPreferredSize(Size proposedSize)
    {
        var size = base.GetPreferredSize(proposedSize);
        return new Size(TargetWidth, size.Height);
    }

    protected override void OnOpening(System.ComponentModel.CancelEventArgs e)
    {
        SyncWidthForDpi();
        base.OnOpening(e);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        SyncWidthForDpi();
        PerformLayout();
    }
}

internal sealed class MenuHeaderItem : ToolStripMenuItem
{
    private string subtitle;

    public MenuHeaderItem(string title, string subtitle)
    {
        Text = title;
        this.subtitle = subtitle;
        Enabled = false;
        AccessibleName = $"{title}，{subtitle}";
    }

    internal void SetSubtitle(string value)
    {
        subtitle = value;
        AccessibleName = $"{Text}，{value}";
    }

    public override Size GetPreferredSize(Size constrainingSize)
    {
        int dpi = Owner?.DeviceDpi ?? 96;
        return new Size(TrayTheme.Scale(FluentContextMenu.BaseWidth, dpi), TrayTheme.Scale(32, dpi));
    }

    internal void Render(Graphics g, Rectangle bounds, TrayPalette palette)
    {
        int dpi = (int)Math.Round(g.DpiX);
        int padX = TrayTheme.Scale(12, dpi);
        const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix;

        using var titleFont = TrayTheme.CreateUiFont(9.5f, FontStyle.Bold);
        using var subFont = TrayTheme.CreateUiFont(8.5f, FontStyle.Regular);
        var content = new Rectangle(bounds.Left + padX, bounds.Top, Math.Max(0, bounds.Width - padX * 2), bounds.Height);

        TextRenderer.DrawText(g, Text, titleFont, content, palette.TextPrimary, flags | TextFormatFlags.Left);
        if (!string.IsNullOrWhiteSpace(subtitle))
            TextRenderer.DrawText(g, subtitle, subFont, content, palette.TextSecondary, flags | TextFormatFlags.Right);
    }
}

internal sealed class EmptyStateMenuItem : ToolStripMenuItem
{
    public EmptyStateMenuItem(string message)
    {
        Text = message;
        Enabled = false;
        AccessibleName = message;
    }

    public override Size GetPreferredSize(Size constrainingSize)
    {
        int dpi = Owner?.DeviceDpi ?? 96;
        return new Size(TrayTheme.Scale(FluentContextMenu.BaseWidth, dpi), TrayTheme.Scale(46, dpi));
    }

    internal void Render(Graphics g, Rectangle bounds, TrayPalette palette)
    {
        int dpi = (int)Math.Round(g.DpiX);
        int padX = TrayTheme.Scale(12, dpi);
        int iconSize = TrayTheme.Scale(16, dpi);
        var iconRect = new RectangleF(bounds.Left + padX, bounds.Top + (bounds.Height - iconSize) / 2f, iconSize, iconSize);
        using var glyphFont = TrayTheme.CreateGlyphFont(TrayTheme.Scale(14, dpi));
        TrayTheme.DrawGlyph(g, "\uE702", glyphFont, palette.TextSecondary, iconRect);

        using var textFont = TrayTheme.CreateUiFont(9f);
        int textLeft = bounds.Left + padX + iconSize + TrayTheme.Scale(10, dpi);
        var textRect = new Rectangle(textLeft, bounds.Top, Math.Max(0, bounds.Right - textLeft - padX), bounds.Height);
        TextRenderer.DrawText(g, Text, textFont, textRect, palette.TextSecondary,
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

internal sealed class ActionMenuItem : ToolStripMenuItem
{
    private readonly string glyph;

    public ActionMenuItem(string text, string glyph)
    {
        Text = text;
        this.glyph = glyph;
    }

    public override Size GetPreferredSize(Size constrainingSize)
    {
        int dpi = Owner?.DeviceDpi ?? 96;
        return new Size(TrayTheme.Scale(FluentContextMenu.BaseWidth, dpi), TrayTheme.Scale(34, dpi));
    }

    internal void Render(Graphics g, Rectangle bounds, TrayPalette palette)
    {
        int dpi = (int)Math.Round(g.DpiX);
        if (Selected && Enabled)
            DrawHoverCard(g, bounds, dpi, palette);

        int padX = TrayTheme.Scale(12, dpi);
        int iconBox = TrayTheme.Scale(20, dpi);
        var foreColor = Enabled ? palette.TextPrimary : palette.TextDisabled;
        var iconColor = Enabled ? palette.TextSecondary : palette.TextDisabled;

        var iconRect = new RectangleF(bounds.Left + padX, bounds.Top + (bounds.Height - iconBox) / 2f, iconBox, iconBox);
        using var glyphFont = TrayTheme.CreateGlyphFont(TrayTheme.Scale(13, dpi));
        TrayTheme.DrawGlyph(g, glyph, glyphFont, iconColor, iconRect);

        int checkArea = Checked ? TrayTheme.Scale(28, dpi) : 0;
        int textLeft = bounds.Left + padX + iconBox + TrayTheme.Scale(10, dpi);
        var textRect = new Rectangle(textLeft, bounds.Top, Math.Max(0, bounds.Right - textLeft - padX - checkArea), bounds.Height);
        using var textFont = TrayTheme.CreateUiFont(9f);
        TextRenderer.DrawText(g, Text, textFont, textRect, foreColor,
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

        if (Checked)
        {
            int checkSize = TrayTheme.Scale(20, dpi);
            var checkRect = new RectangleF(bounds.Right - padX - checkSize, bounds.Top + (bounds.Height - checkSize) / 2f, checkSize, checkSize);
            using var checkFont = TrayTheme.CreateGlyphFont(TrayTheme.Scale(15, dpi));
            TrayTheme.DrawGlyph(g, "\uE73E", checkFont, palette.AccentCheck, checkRect);
        }
    }

    private static void DrawHoverCard(Graphics g, Rectangle bounds, int dpi, TrayPalette palette)
    {
        int insetX = TrayTheme.Scale(4, dpi);
        int insetY = TrayTheme.Scale(1, dpi);
        var rect = new RectangleF(bounds.Left + insetX, bounds.Top + insetY,
            Math.Max(0, bounds.Width - insetX * 2), Math.Max(0, bounds.Height - insetY * 2));
        using var path = TrayTheme.CreateRoundedRect(rect, TrayTheme.Scale(6, dpi));
        using var brush = new SolidBrush(palette.HoverSurface);
        g.FillPath(brush, path);
    }
}

internal sealed class DeviceMenuItem : ToolStripMenuItem
{
    private readonly Peripheral device;
    private readonly string label;
    private readonly string subtitle;

    public DeviceMenuItem(Peripheral device)
    {
        this.device = device;
        label = device.Name.Length <= 35 ? device.Name : device.Name[..34] + "…";
        subtitle = BuildSubtitle(device);
        Text = $"{label.Replace("&", "&&")}  {device.BatteryText}";

        var details = new List<string> { $"{device.Name}，{device.Connection}，{device.BatteryText}" };
        if (device.BatterySourceText is string source)
            details.Add($"读数来自{source}");
        if (device.StatusDetail is string detail)
            details.Add(detail);
        AccessibleName = string.Join("。", details);
        ToolTipText = string.Join(Environment.NewLine, details);
    }

    public override Size GetPreferredSize(Size constrainingSize)
    {
        int dpi = Owner?.DeviceDpi ?? 96;
        return new Size(TrayTheme.Scale(FluentContextMenu.BaseWidth, dpi), TrayTheme.Scale(54, dpi));
    }

    internal void Render(Graphics g, Rectangle bounds, TrayPalette palette)
    {
        int dpi = (int)Math.Round(g.DpiX);
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        if (Selected)
        {
            int insetX = TrayTheme.Scale(4, dpi);
            int insetY = TrayTheme.Scale(2, dpi);
            var hoverRect = new RectangleF(bounds.Left + insetX, bounds.Top + insetY,
                Math.Max(0, bounds.Width - insetX * 2), Math.Max(0, bounds.Height - insetY * 2));
            using var hoverPath = TrayTheme.CreateRoundedRect(hoverRect, TrayTheme.Scale(8, dpi));
            using var hoverBrush = new SolidBrush(palette.HoverSurface);
            g.FillPath(hoverBrush, hoverPath);
        }

        int padX = TrayTheme.Scale(12, dpi);
        int badgeSize = TrayTheme.Scale(34, dpi);
        var badgeRect = new RectangleF(bounds.Left + padX, bounds.Top + (bounds.Height - badgeSize) / 2f, badgeSize, badgeSize);
        using (var badgePath = TrayTheme.CreateRoundedRect(badgeRect, TrayTheme.Scale(8, dpi)))
        using (var badgeBrush = new SolidBrush(palette.IconBadge))
        {
            g.FillPath(badgeBrush, badgePath);
        }

        using (var deviceGlyphFont = TrayTheme.CreateGlyphFont(TrayTheme.Scale(16, dpi)))
        {
            TrayTheme.DrawGlyph(g, DeviceGlyph(device.Kind), deviceGlyphFont, palette.TextPrimary, badgeRect);
        }

        var accent = TrayTheme.BatteryColor(device, palette);
        const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter;
        const TextFormatFlags valueFlags = flags | TextFormatFlags.NoPadding;

        using var nameFont = TrayTheme.CreateUiFont(9.5f, FontStyle.Regular);
        using var subFont = TrayTheme.CreateUiFont(8f, FontStyle.Regular);
        using var batteryFont = TrayTheme.CreateUiFont(9f, FontStyle.Bold);

        string displayBattery = device.Battery is int pct && !device.HasBatteryLevelOnly
            ? $"{pct}%"
            : device.BatteryText;
        var activeBatteryFont = device.Battery.HasValue ? batteryFont : subFont;
        int batteryTextWidth = TextRenderer.MeasureText(g, displayBattery, activeBatteryFont, Size.Empty, valueFlags).Width;
        int batteryIconWidth = TrayTheme.Scale(26, dpi);
        int batteryIconHeight = TrayTheme.Scale(13, dpi);
        int iconTextGap = TrayTheme.Scale(7, dpi);
        int rightColumnWidth = batteryTextWidth + iconTextGap + batteryIconWidth;
        int rightColumnLeft = bounds.Right - padX - rightColumnWidth;

        int textLeft = (int)Math.Ceiling(badgeRect.Right) + TrayTheme.Scale(11, dpi);
        int textWidth = Math.Max(0, rightColumnLeft - textLeft - TrayTheme.Scale(10, dpi));

        int topRowY = bounds.Top + TrayTheme.Scale(8, dpi);
        int topRowH = TrayTheme.Scale(19, dpi);
        int bottomRowY = bounds.Top + TrayTheme.Scale(29, dpi);
        int bottomRowH = TrayTheme.Scale(17, dpi);

        TextRenderer.DrawText(g, label, nameFont, new Rectangle(textLeft, topRowY, textWidth, topRowH),
            palette.TextPrimary, flags | TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(g, subtitle, subFont, new Rectangle(textLeft, bottomRowY, textWidth, bottomRowH),
            palette.TextSecondary, flags | TextFormatFlags.EndEllipsis);

        float iconX = bounds.Right - padX - batteryIconWidth;
        float iconY = bounds.Top + (bounds.Height - batteryIconHeight) / 2f;
        DrawBatterySymbol(g, new RectangleF(iconX, iconY, batteryIconWidth, batteryIconHeight), device, accent, palette, dpi);

        int valueRight = (int)Math.Floor(iconX) - iconTextGap;
        var valueRect = new Rectangle(valueRight - batteryTextWidth, bounds.Top, batteryTextWidth, bounds.Height);
        TextRenderer.DrawText(g, displayBattery, activeBatteryFont, valueRect, accent, valueFlags | TextFormatFlags.Right);

        g.Restore(state);
    }

    private static void DrawBatterySymbol(Graphics g, RectangleF bounds, Peripheral device, Color accent, TrayPalette palette, int dpi)
    {
        float scale = dpi / 96f;
        float stroke = Math.Max(1.25f, 1.35f * scale);
        float nubGap = Math.Max(1f, 1.2f * scale);
        float nubWidth = Math.Max(2f, 2.3f * scale);
        float nubHeight = Math.Max(4f, bounds.Height * 0.44f);
        float bodyWidth = Math.Max(8f, bounds.Width - nubGap - nubWidth);
        float radius = Math.Max(2f, 2.8f * scale);

        var bodyRect = new RectangleF(bounds.Left + stroke / 2f, bounds.Top + stroke / 2f,
            bodyWidth - stroke, bounds.Height - stroke);
        var outlineColor = device.Battery.HasValue
            ? Color.FromArgb(205, accent)
            : palette.BatteryUnknown;

        using (var bodyPath = TrayTheme.CreateRoundedRect(bodyRect, radius))
        using (var bgBrush = new SolidBrush(palette.Track))
        using (var borderPen = new Pen(outlineColor, stroke))
        {
            if (device.Battery.HasValue)
                g.FillPath(bgBrush, bodyPath);
            g.DrawPath(borderPen, bodyPath);
        }

        var nubRect = new RectangleF(bounds.Left + bodyWidth + nubGap,
            bounds.Top + (bounds.Height - nubHeight) / 2f, nubWidth, nubHeight);
        using (var nubPath = TrayTheme.CreateRoundedRect(nubRect, Math.Max(0.8f, nubWidth / 2f)))
        using (var nubBrush = new SolidBrush(outlineColor))
        {
            g.FillPath(nubBrush, nubPath);
        }

        if (device.Battery is int percent && percent > 0)
        {
            float inset = stroke + Math.Max(1.1f, 1.2f * scale);
            float innerWidth = Math.Max(0f, bodyRect.Width - inset * 2f + stroke);
            float innerHeight = Math.Max(2f, bodyRect.Height - inset * 2f + stroke);
            float fillWidth = Math.Min(innerWidth, Math.Max(Math.Min(innerWidth, 2.6f * scale), innerWidth * Math.Clamp(percent, 0, 100) / 100f));
            var fillRect = new RectangleF(bounds.Left + inset, bounds.Top + inset, fillWidth, innerHeight);
            using var fillPath = TrayTheme.CreateRoundedRect(fillRect, Math.Max(1f, 1.4f * scale));
            using var fillBrush = new SolidBrush(accent);
            g.FillPath(fillBrush, fillPath);
        }
    }

    private static string BuildSubtitle(Peripheral device) => device switch
    {
        { ReceiverStatus: ReceiverLink.Offline } => $"{device.Connection} · 离线",
        { ReceiverStatus: ReceiverLink.Unconfirmed } => $"{device.Connection} · 未确认在线",
        _ => device.Connection,
    };

    private static string DeviceGlyph(PeripheralKind kind) => kind switch
    {
        PeripheralKind.Mouse => "\uE962",
        PeripheralKind.Keyboard => "\uE765",
        PeripheralKind.Headphones => "\uE7F6",
        PeripheralKind.Gamepad => "\uE7FC",
        _ => "\uE8CE",
    };
}

internal sealed class DeviceMenuRenderer : ToolStripRenderer
{
    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        var palette = TrayTheme.Current();
        using var brush = new SolidBrush(palette.Surface);
        e.Graphics.FillRectangle(brush, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        var palette = TrayTheme.Current();
        var rect = new Rectangle(0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        using var pen = new Pen(palette.Border);
        e.Graphics.DrawRectangle(pen, rect);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var palette = TrayTheme.Current();
        int dpi = (int)Math.Round(e.Graphics.DpiX);
        int inset = TrayTheme.Scale(12, dpi);
        int y = e.Item.Height / 2;
        using var pen = new Pen(palette.Divider);
        e.Graphics.DrawLine(pen, inset, y, Math.Max(inset, e.Item.Width - inset), y);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        var palette = TrayTheme.Current();
        int visibleWidth = e.ToolStrip is not null
            ? Math.Min(e.Item.Width, Math.Max(0, e.ToolStrip.ClientSize.Width - e.Item.Bounds.Left))
            : e.Item.Width;
        var bounds = new Rectangle(0, 0, visibleWidth, e.Item.Height);
        switch (e.Item)
        {
            case MenuHeaderItem header:
                header.Render(e.Graphics, bounds, palette);
                break;
            case EmptyStateMenuItem empty:
                empty.Render(e.Graphics, bounds, palette);
                break;
            case DeviceMenuItem device:
                device.Render(e.Graphics, bounds, palette);
                break;
            case ActionMenuItem action:
                action.Render(e.Graphics, bounds, palette);
                break;
            default:
                base.OnRenderMenuItemBackground(e);
                break;
        }
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (e.Item is MenuHeaderItem or EmptyStateMenuItem or DeviceMenuItem or ActionMenuItem)
            return;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
    {
        if (e.Item is MenuHeaderItem or EmptyStateMenuItem or DeviceMenuItem or ActionMenuItem)
            return;
        base.OnRenderItemImage(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        if (e.Item is MenuHeaderItem or EmptyStateMenuItem or DeviceMenuItem or ActionMenuItem)
            return;
        base.OnRenderItemCheck(e);
    }
}
