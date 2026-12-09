using System;
using System.Threading;
using Forms = System.Windows.Forms;

namespace WirelessDeviceManagement;

internal static class Program
{
    internal const string InstanceMutexName = @"Local\WirelessDeviceManagement.Tray";
    internal const string ActivationEventName = @"Local\WirelessDeviceManagement.ShowMenu";

    [STAThread]
    private static void Main()
    {
        using var instance = new Mutex(true, InstanceMutexName, out bool firstInstance);
        if (!firstInstance)
        {
            SignalRunningInstance(ActivationEventName);
            return;
        }

        Forms.Application.SetHighDpiMode(Forms.HighDpiMode.PerMonitorV2);
        Forms.Application.EnableVisualStyles();
        using var tray = new TrayController();
        Forms.Application.Run(tray);
    }

    internal static bool SignalRunningInstance(string eventName)
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(eventName, out var activateEvent))
            {
                using (activateEvent)
                    return activateEvent.Set();
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
        {
            // Ignore if another desktop session owns the event name.
        }
        return false;
    }
}
