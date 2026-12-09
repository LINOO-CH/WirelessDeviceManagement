using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace WirelessDeviceManagement;

internal static class TrayIconFactory
{
    private const int LowBatteryThreshold = 20;

    public static Icon Create(IReadOnlyList<Peripheral>? devices)
    {
        bool lightTaskbar = TrayTheme.IsLightTaskbar();
        var (level, hasLowBattery) = SummarizeState(devices);
        int size = Math.Clamp(SystemInformation.SmallIconSize.Width, 16, 48);

        using var bitmap = new Bitmap(size, size);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
        graphics.Clear(Color.Transparent);

        var outlineColor = SystemInformation.HighContrast
            ? SystemColors.WindowText
            : lightTaskbar ? Color.FromArgb(24, 24, 27) : Color.FromArgb(244, 244, 245);

        var fillColor = SystemInformation.HighContrast ? SystemColors.WindowText
            : hasLowBattery ? Color.FromArgb(220, 53, 69)
            : level is <= 50 ? Color.FromArgb(217, 130, 15)
            : level.HasValue ? Color.FromArgb(34, 160, 89)
            : outlineColor;

        float stroke = Math.Max(1.4f, size / 11f);
        float marginX = size * 0.08f;
        float bodyHeight = size * 0.54f;
        float bodyTop = (size - bodyHeight) / 2f;
        float nubWidth = Math.Max(1.8f, size * 0.10f);
        float nubGap = Math.Max(1f, size * 0.04f);
        float bodyWidth = size - marginX * 2f - nubWidth - nubGap;
        float radius = Math.Max(2f, size * 0.13f);

        var bodyRect = new RectangleF(marginX, bodyTop, bodyWidth, bodyHeight);
        using (var path = TrayTheme.CreateRoundedRect(bodyRect, radius))
        using (var pen = new Pen(outlineColor, stroke))
        {
            graphics.DrawPath(pen, path);
        }

        float nubHeight = bodyHeight * 0.44f;
        var nubRect = new RectangleF(bodyRect.Right + nubGap, bodyTop + (bodyHeight - nubHeight) / 2f, nubWidth, nubHeight);
        using (var nubBrush = new SolidBrush(outlineColor))
        using (var nubPath = TrayTheme.CreateRoundedRect(nubRect, Math.Max(1f, nubWidth / 2f)))
        {
            graphics.FillPath(nubBrush, nubPath);
        }

        if (level is int percent && percent > 0)
        {
            float pad = stroke + Math.Max(1.2f, size * 0.05f);
            float innerWidth = Math.Max(0f, bodyRect.Width - pad * 2f);
            float innerHeight = Math.Max(1f, bodyRect.Height - pad * 2f);
            float fillWidth = Math.Max(Math.Min(innerWidth, Math.Max(2f, stroke)), innerWidth * Math.Clamp(percent, 0, 100) / 100f);
            var fillRect = new RectangleF(bodyRect.Left + pad, bodyRect.Top + pad, fillWidth, innerHeight);
            using var fillBrush = new SolidBrush(fillColor);
            using var fillPath = TrayTheme.CreateRoundedRect(fillRect, Math.Max(1f, radius * 0.45f));
            graphics.FillPath(fillBrush, fillPath);
        }

        IntPtr hIcon = bitmap.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    internal static (int? LowestLevel, bool HasLowBattery) SummarizeState(IReadOnlyList<Peripheral>? devices)
    {
        if (devices is null || devices.Count == 0)
            return (null, false);

        int? lowest = null;
        bool hasLowBattery = false;
        foreach (var device in devices)
        {
            if (device.Battery is int level)
            {
                lowest = lowest.HasValue ? Math.Min(lowest.Value, level) : level;
                if (level <= LowBatteryThreshold)
                    hasLowBattery = true;
            }
        }
        return (lowest, hasLowBattery);
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr icon);
}
