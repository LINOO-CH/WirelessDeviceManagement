using System;
using System.IO;
using Microsoft.Win32;

namespace WirelessDeviceManagement;

internal static class LoginStartup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "WirelessDeviceManagement";

    public static bool Initialize()
    {
        using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: false);
        if (run?.GetValue(ValueName) is not string existing)
            return false;

        if (TryFormatCommand(Environment.ProcessPath) is string expected &&
            !string.Equals(existing, expected, StringComparison.OrdinalIgnoreCase))
        {
            using var writableRun = Registry.CurrentUser.CreateSubKey(RunKey);
            writableRun.SetValue(ValueName, expected, RegistryValueKind.String);
        }
        return true;
    }

    public static void SetEnabled(bool enabled)
    {
        using var run = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
            run.SetValue(ValueName, FormatCommand(Environment.ProcessPath), RegistryValueKind.String);
        else
            run.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    internal static string? TryFormatCommand(string? path)
    {
        if (path is null || path.Length + 2 > 260 || !Path.IsPathFullyQualified(path) ||
            string.Equals(Path.GetFileName(path), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
            return null;

        return $"\"{path}\"";
    }

    internal static string FormatCommand(string? path) =>
        TryFormatCommand(path) ?? throw new InvalidOperationException("没有可用于开机启动的应用程序路径。");
}
