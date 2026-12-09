using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace WirelessDeviceManagement;

/// <summary>
/// Builds a privacy-sanitized Markdown diagnostic report for GitHub device-compatibility issues.
/// Never includes Bluetooth MAC addresses, USB serial numbers, or local user paths.
/// </summary>
internal static partial class DiagnosticExporter
{
    [GeneratedRegex(@"VID_[0-9A-Fa-f]{4}&PID_[0-9A-Fa-f]{4}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UsbVidPidRegex();

    internal static string SanitizeHardwareId(string? rawId)
    {
        if (string.IsNullOrWhiteSpace(rawId))
            return "Redacted";

        var match = UsbVidPidRegex().Match(rawId);
        return match.Success ? match.Value.ToUpperInvariant() : "Redacted";
    }

    internal static string CollectAndBuildReport(IReadOnlyList<Peripheral>? devices)
    {
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
        var os = RuntimeInformation.OSDescription.Trim();
        var arch = RuntimeInformation.ProcessArchitecture.ToString();
        var culture = CultureInfo.CurrentUICulture.Name;
        var hidEntries = CollectHidEntries();
        return BuildReport(devices, hidEntries, version, os, arch, culture);
    }

    internal static IReadOnlyList<SanitizedHidEntry> CollectHidEntries()
    {
        var entries = new List<SanitizedHidEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in HidTransport.GetHidPaths())
        {
            string vidPid = SanitizeHardwareId(path);
            if (vidPid == "Redacted")
                continue;

            using var handle = HidTransport.OpenHidMetadataHandle(path);
            if (handle.IsInvalid || !HidTransport.TryGetCollectionInfo(handle, out var info))
                continue;

            string product = "";
            if (WindowsDeviceApi.FindUsbDeviceForInterface(path) is uint usbInstance)
                product = SanitizeProductName(WindowsDeviceApi.GetUsbProductName(usbInstance) ?? WindowsDeviceApi.GetDisplayName(usbInstance));

            string reportIds = FormatReportIds(info);
            string dedupeKey = $"{vidPid}|{product}|{info.UsagePage:X4}|{info.Usage:X4}|{info.InputLength}|{info.OutputLength}|{info.FeatureLength}|{reportIds}";
            if (seen.Add(dedupeKey))
                entries.Add(new SanitizedHidEntry(vidPid, product, info.UsagePage, info.Usage, info.InputLength, info.OutputLength, info.FeatureLength, reportIds));
        }

        return entries
            .OrderBy(e => e.VidPid, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.UsagePage)
            .ThenBy(e => e.Usage)
            .ToArray();
    }

    internal static string BuildReport(
        IReadOnlyList<Peripheral>? devices,
        IReadOnlyList<SanitizedHidEntry> hidEntries,
        string appVersion,
        string osDescription,
        string arch,
        string uiCulture)
    {
        var sb = new StringBuilder();
        sb.AppendLine("### Wireless Device Management — Sanitized Diagnostics");
        sb.AppendLine();
        sb.AppendLine($"- **App Version**: `v{appVersion}` ({arch})");
        sb.AppendLine($"- **OS**: `{osDescription}`");
        sb.AppendLine($"- **UI Culture**: `{uiCulture}`");
        sb.AppendLine();
        sb.AppendLine("#### Detected Peripherals");
        sb.AppendLine();

        if (devices is null || devices.Count == 0)
        {
            sb.AppendLine("_None_");
        }
        else
        {
            sb.AppendLine("| Device | Kind | Connection | Battery | Source | Status |");
            sb.AppendLine("| :--- | :--- | :--- | :--- | :--- | :--- |");
            foreach (var d in devices)
            {
                string name = EscapeMarkdownCell(SanitizeProductName(d.Name));
                string conn = EscapeMarkdownCell(d.Connection);
                string battery = EscapeMarkdownCell(d.BatteryText);
                string source = EscapeMarkdownCell(d.Source?.ToString() ?? "-");
                string status = EscapeMarkdownCell(d.ReceiverStatus?.ToString() ?? "Online");
                sb.AppendLine($"| {name} | {d.Kind} | {conn} | {battery} | {source} | {status} |");
            }
        }

        sb.AppendLine();
        sb.AppendLine("#### USB HID Collections (VID/PID Only, Serials Redacted)");
        sb.AppendLine();

        if (hidEntries.Count == 0)
        {
            sb.AppendLine("_None_");
        }
        else
        {
            sb.AppendLine("| VID/PID | Product | UsagePage | Usage | In/Out/Feat | Report IDs |");
            sb.AppendLine("| :--- | :--- | :--- | :--- | :--- | :--- |");
            foreach (var h in hidEntries)
            {
                string product = string.IsNullOrWhiteSpace(h.Product) ? "-" : EscapeMarkdownCell(h.Product);
                string ids = string.IsNullOrWhiteSpace(h.ReportIds) ? "-" : EscapeMarkdownCell(h.ReportIds);
                sb.AppendLine($"| `{h.VidPid}` | {product} | `0x{h.UsagePage:X4}` | `0x{h.Usage:X4}` | `{h.InputLength}/{h.OutputLength}/{h.FeatureLength}` | `{ids}` |");
            }
        }

        return sb.ToString();
    }

    private static string FormatReportIds(HidTransport.HidCollectionInfo info)
    {
        var parts = new List<string>(3);
        if (info.InputReportIds.Length > 0)
            parts.Add("In:" + string.Join(",", info.InputReportIds.Select(b => $"0x{b:X2}")));
        if (info.OutputReportIds.Length > 0)
            parts.Add("Out:" + string.Join(",", info.OutputReportIds.Select(b => $"0x{b:X2}")));
        if (info.FeatureReportIds.Length > 0)
            parts.Add("Feat:" + string.Join(",", info.FeatureReportIds.Select(b => $"0x{b:X2}")));
        return string.Join(" ", parts);
    }

    private static string SanitizeProductName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "";
        return value.Replace('\r', ' ').Replace('\n', ' ').Trim();
    }

    private static string EscapeMarkdownCell(string value) =>
        value.Replace("|", "\\|", StringComparison.Ordinal);

    internal readonly record struct SanitizedHidEntry(
        string VidPid,
        string Product,
        ushort UsagePage,
        ushort Usage,
        int InputLength,
        int OutputLength,
        int FeatureLength,
        string ReportIds);
}
