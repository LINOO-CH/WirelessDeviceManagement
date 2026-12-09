using System;
using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace WirelessDeviceManagement;

/// <summary>
/// Manual-only GitHub Releases update checker. Never runs automatically in the background.
/// </summary>
internal static class UpdateChecker
{
    internal const string LatestReleaseApiUrl = "https://api.github.com/repos/LINOO-CH/WirelessDeviceManagement/releases/latest";
    internal const string ReleasesPageUrl = "https://github.com/LINOO-CH/WirelessDeviceManagement/releases";
    private const string AllowedReleaseUrlPrefix = "https://github.com/LINOO-CH/WirelessDeviceManagement/";
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromSeconds(8);
    private static readonly HttpClient SharedClient = CreateClient();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = RequestTimeout };
        var version = GetCurrentVersion().ToString(3);
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"WirelessDeviceManagement/{version}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    internal static Version GetCurrentVersion()
    {
        var raw = Assembly.GetExecutingAssembly().GetName().Version;
        return raw is null ? new Version(1, 0, 0) : new Version(Math.Max(0, raw.Major), Math.Max(0, raw.Minor), Math.Max(0, raw.Build));
    }

    internal static async Task<UpdateCheckResult> CheckLatestAsync(CancellationToken token)
    {
        var current = GetCurrentVersion();
        try
        {
            using var response = await SharedClient.GetAsync(LatestReleaseApiUrl, token).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return UpdateCheckResult.Failed(current);

            await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: token).ConfigureAwait(false);
            var root = doc.RootElement;
            string? tag = root.TryGetProperty("tag_name", out var tagProp) ? tagProp.GetString() : null;
            string? htmlUrl = root.TryGetProperty("html_url", out var urlProp) ? urlProp.GetString() : null;
            return CompareRelease(current, tag, htmlUrl);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return UpdateCheckResult.Failed(current);
        }
    }

    internal static bool TryParseVersion(string? tag, out Version version)
    {
        version = new Version(0, 0, 0);
        if (string.IsNullOrWhiteSpace(tag))
            return false;

        string trimmed = tag.Trim();
        if (trimmed.StartsWith('v') || trimmed.StartsWith('V'))
            trimmed = trimmed[1..];
        int suffixIndex = trimmed.IndexOfAny(['-', '+']);
        if (suffixIndex >= 0)
            trimmed = trimmed[..suffixIndex];

        if (!Version.TryParse(trimmed, out var parsed))
            return false;

        version = new Version(
            Math.Max(0, parsed.Major),
            Math.Max(0, parsed.Minor),
            Math.Max(0, parsed.Build));
        return true;
    }

    internal static bool IsSafeReleaseUrl(string? url) =>
        !string.IsNullOrWhiteSpace(url) &&
        Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        uri.AbsoluteUri.StartsWith(AllowedReleaseUrlPrefix, StringComparison.OrdinalIgnoreCase);

    internal static UpdateCheckResult CompareRelease(Version current, string? latestTag, string? htmlUrl)
    {
        if (!TryParseVersion(latestTag, out var latest))
            return UpdateCheckResult.Failed(current);

        string safeUrl = IsSafeReleaseUrl(htmlUrl) ? htmlUrl! : ReleasesPageUrl;
        string displayTag = latestTag!.Trim().StartsWith('v') || latestTag.Trim().StartsWith('V')
            ? latestTag.Trim()
            : $"v{latest.ToString(3)}";

        return latest > current
            ? new UpdateCheckResult(UpdateStatus.UpdateAvailable, current, displayTag, safeUrl)
            : new UpdateCheckResult(UpdateStatus.UpToDate, current, displayTag, safeUrl);
    }

    internal static void ShowResultDialog(UpdateCheckResult result)
    {
        string currentText = result.CurrentVersion.ToString(3);
        switch (result.Status)
        {
            case UpdateStatus.UpdateAvailable:
            {
                var openButton = new TaskDialogButton(AppStrings.UpdateOpenRelease);
                var laterButton = new TaskDialogButton(AppStrings.UpdateLater);
                var page = new TaskDialogPage
                {
                    Caption = AppStrings.UpdateDialogCaption,
                    Heading = AppStrings.UpdateAvailableHeading(result.LatestTag ?? ""),
                    Text = AppStrings.UpdateAvailableBody(currentText, result.LatestTag ?? ""),
                    Icon = TaskDialogIcon.Information,
                    AllowCancel = true,
                    DefaultButton = openButton,
                    Buttons = { openButton, laterButton },
                };
                if (TaskDialog.ShowDialog(page, TaskDialogStartupLocation.CenterScreen) == openButton)
                    OpenUrl(result.ReleaseUrl);
                break;
            }
            case UpdateStatus.UpToDate:
            {
                var ok = new TaskDialogButton(AppStrings.UpdateClose);
                var page = new TaskDialogPage
                {
                    Caption = AppStrings.UpdateDialogCaption,
                    Heading = AppStrings.UpdateUpToDateHeading,
                    Text = AppStrings.UpdateUpToDateBody(currentText),
                    Icon = TaskDialogIcon.Information,
                    AllowCancel = true,
                    DefaultButton = ok,
                    Buttons = { ok },
                };
                TaskDialog.ShowDialog(page, TaskDialogStartupLocation.CenterScreen);
                break;
            }
            default:
            {
                var openButton = new TaskDialogButton(AppStrings.UpdateOpenRelease);
                var closeButton = new TaskDialogButton(AppStrings.UpdateClose);
                var page = new TaskDialogPage
                {
                    Caption = AppStrings.UpdateDialogCaption,
                    Heading = AppStrings.UpdateFailedHeading,
                    Text = AppStrings.UpdateFailedBody,
                    Icon = TaskDialogIcon.Warning,
                    AllowCancel = true,
                    DefaultButton = closeButton,
                    Buttons = { openButton, closeButton },
                };
                if (TaskDialog.ShowDialog(page, TaskDialogStartupLocation.CenterScreen) == openButton)
                    OpenUrl(ReleasesPageUrl);
                break;
            }
        }
    }

    private static void OpenUrl(string? url)
    {
        string target = IsSafeReleaseUrl(url) ? url! : ReleasesPageUrl;
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // Ignore browser launch failures on restricted systems.
        }
    }

    internal enum UpdateStatus { UpToDate, UpdateAvailable, Failed }

    internal sealed record UpdateCheckResult(UpdateStatus Status, Version CurrentVersion, string? LatestTag, string ReleaseUrl)
    {
        public static UpdateCheckResult Failed(Version current) =>
            new(UpdateStatus.Failed, current, null, ReleasesPageUrl);
    }
}
