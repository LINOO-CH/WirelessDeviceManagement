using System;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace WirelessDeviceManagement;

internal static class FirstLaunchSettings
{
    private const string SettingsKey = @"Software\WirelessDeviceManagement";
    private const string WelcomeShown = "WelcomeShown";

    internal static bool TryMarkShown()
    {
        try
        {
            using var settings = Registry.CurrentUser.CreateSubKey(SettingsKey);
            return TryMarkShown(settings);
        }
        catch (Exception ex) when (ex is IOException or SecurityException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    internal static bool TryMarkShown(RegistryKey settings)
    {
        if (settings.GetValue(WelcomeShown) is 1)
            return false;

        settings.SetValue(WelcomeShown, 1, RegistryValueKind.DWord);
        return true;
    }
}
