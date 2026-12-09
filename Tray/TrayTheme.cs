using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WirelessDeviceManagement;

internal sealed record TrayPalette(
    bool IsDark,
    Color Surface,
    Color Border,
    Color HoverSurface,
    Color IconBadge,
    Color TextPrimary,
    Color TextSecondary,
    Color TextDisabled,
    Color Divider,
    Color Track,
    Color BatteryGood,
    Color BatteryMedium,
    Color BatteryLow,
    Color BatteryUnknown,
    Color AccentCheck);

internal static class TrayTheme
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmWindowCornerPreference = 33;
    private const int DwmCornerRound = 2;

    private static readonly TrayPalette LightPalette = new(
        IsDark: false,
        Surface: Color.FromArgb(251, 251, 253),
        Border: Color.FromArgb(223, 223, 229),
        HoverSurface: Color.FromArgb(238, 240, 244),
        IconBadge: Color.FromArgb(241, 243, 247),
        TextPrimary: Color.FromArgb(24, 24, 27),
        TextSecondary: Color.FromArgb(107, 114, 128),
        TextDisabled: Color.FromArgb(156, 163, 175),
        Divider: Color.FromArgb(231, 232, 238),
        Track: Color.FromArgb(229, 231, 235),
        BatteryGood: Color.FromArgb(21, 128, 61),
        BatteryMedium: Color.FromArgb(180, 83, 9),
        BatteryLow: Color.FromArgb(220, 38, 38),
        BatteryUnknown: Color.FromArgb(113, 113, 122),
        AccentCheck: Color.FromArgb(29, 111, 216));

    private static readonly TrayPalette DarkPalette = new(
        IsDark: true,
        Surface: Color.FromArgb(36, 37, 41),
        Border: Color.FromArgb(56, 58, 66),
        HoverSurface: Color.FromArgb(50, 52, 60),
        IconBadge: Color.FromArgb(47, 49, 57),
        TextPrimary: Color.FromArgb(244, 244, 246),
        TextSecondary: Color.FromArgb(156, 163, 175),
        TextDisabled: Color.FromArgb(113, 113, 122),
        Divider: Color.FromArgb(52, 54, 62),
        Track: Color.FromArgb(59, 62, 71),
        BatteryGood: Color.FromArgb(52, 211, 153),
        BatteryMedium: Color.FromArgb(251, 191, 36),
        BatteryLow: Color.FromArgb(248, 113, 113),
        BatteryUnknown: Color.FromArgb(156, 163, 175),
        AccentCheck: Color.FromArgb(96, 165, 250));

    public static TrayPalette Current()
    {
        if (SystemInformation.HighContrast)
        {
            return new TrayPalette(
                IsDark: false,
                Surface: SystemColors.Menu,
                Border: SystemColors.WindowFrame,
                HoverSurface: SystemColors.Highlight,
                IconBadge: SystemColors.Control,
                TextPrimary: SystemColors.MenuText,
                TextSecondary: SystemColors.GrayText,
                TextDisabled: SystemColors.GrayText,
                Divider: SystemColors.GrayText,
                Track: SystemColors.ControlDark,
                BatteryGood: SystemColors.MenuText,
                BatteryMedium: SystemColors.MenuText,
                BatteryLow: SystemColors.MenuText,
                BatteryUnknown: SystemColors.GrayText,
                AccentCheck: SystemColors.MenuText);
        }

        return IsLightAppsTheme() ? LightPalette : DarkPalette;
    }

    public static bool IsLightTaskbar() => ReadPersonalizeBool("SystemUsesLightTheme", defaultValue: false);

    public static bool IsLightAppsTheme() => ReadPersonalizeBool("AppsUseLightTheme", defaultValue: true);

    public static void ApplyWindowFrame(IntPtr handle, TrayPalette palette)
    {
        if (handle == IntPtr.Zero)
            return;

        int cornerPreference = DwmCornerRound;
        _ = DwmSetWindowAttribute(handle, DwmWindowCornerPreference, ref cornerPreference, sizeof(int));

        int darkMode = palette.IsDark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, DwmUseImmersiveDarkMode, ref darkMode, sizeof(int));
    }

    public static int Scale(int value, int dpi) => (value * dpi + 48) / 96;

    public static Font CreateUiFont(float sizePoints, FontStyle style = FontStyle.Regular)
    {
        var family = SystemFonts.MessageBoxFont?.FontFamily.Name ?? "Segoe UI";
        return new Font(family, sizePoints, style, GraphicsUnit.Point);
    }

    public static Font CreateGlyphFont(int pixels)
    {
        var font = new Font("Segoe Fluent Icons", pixels, GraphicsUnit.Pixel);
        if (font.Name == "Segoe Fluent Icons")
            return font;
        font.Dispose();
        return new Font("Segoe MDL2 Assets", pixels, GraphicsUnit.Pixel);
    }

    public static void DrawGlyph(Graphics graphics, string glyph, Font font, Color color, RectangleF bounds)
    {
        var state = graphics.Save();
        graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var brush = new SolidBrush(color);
        using var align = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        graphics.DrawString(glyph, font, brush, bounds, align);
        graphics.Restore(state);
    }

    public static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
    {
        float diameter = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
        var path = new GraphicsPath();
        if (diameter <= 0.5f)
        {
            path.AddRectangle(bounds);
            return path;
        }
        path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Color BatteryColor(Peripheral device, TrayPalette palette) => device switch
    {
        { Battery: <= 20 } => palette.BatteryLow,
        { Battery: <= 50 } => palette.BatteryMedium,
        { Battery: > 50 } => palette.BatteryGood,
        _ => palette.BatteryUnknown,
    };

    private static bool ReadPersonalizeBool(string valueName, bool defaultValue)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey, writable: false);
            return key?.GetValue(valueName) is int value ? value != 0 : defaultValue;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            return defaultValue;
        }
    }

    [DllImport("dwmapi.dll", ExactSpelling = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
