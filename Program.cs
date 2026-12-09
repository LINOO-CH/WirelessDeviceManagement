using System;
using System.Threading;
using Forms = System.Windows.Forms;

namespace WirelessDeviceManagement;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        using var instance = new Mutex(true, @"Local\WirelessDeviceManagement.Tray", out bool firstInstance);
        if (!firstInstance)
            return;

        Forms.Application.SetHighDpiMode(Forms.HighDpiMode.PerMonitorV2);
        Forms.Application.EnableVisualStyles();
        using var tray = new TrayController();
        Forms.Application.Run(tray);
    }
}
