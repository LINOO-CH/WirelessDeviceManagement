using System;
using System.Windows.Forms;

namespace WirelessDeviceManagement;

internal static class StartupGuide
{
    internal static bool OfferStartupOptIn(bool startupEnabled, Func<bool> tryMarkShown, Func<bool> prompt)
    {
        if (startupEnabled)
        {
            _ = tryMarkShown();
            return false;
        }

        return tryMarkShown() && prompt();
    }

    internal static bool Prompt()
    {
        var startWithWindows = new TaskDialogVerificationCheckBox { Text = AppStrings.ActionStartup };
        var done = new TaskDialogButton(AppStrings.WelcomeDoneButton);
        var page = new TaskDialogPage
        {
            Caption = AppStrings.AppTitle,
            Heading = AppStrings.WelcomeHeading,
            Text = AppStrings.WelcomeBody,
            Icon = TaskDialogIcon.Information,
            Verification = startWithWindows,
            AllowCancel = true,
            DefaultButton = done,
            Buttons = { done },
        };
        return TaskDialog.ShowDialog(page, TaskDialogStartupLocation.CenterScreen) == done && startWithWindows.Checked;
    }
}
