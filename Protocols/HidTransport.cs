using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace WirelessDeviceManagement;

internal static class HidTransport
{
    private const uint AccessMetadataOnly = 0;
    private const uint GenericRead = 0x80000000;
    private const uint GenericReadWrite = 0xC0000000;
    private const int HidpStatusSuccess = 0x00110000;
    private const int HidpInput = 0;
    private const int HidpOutput = 1;
    private const int HidpFeature = 2;
    private static readonly Guid HidInterface = new("4D1E55B2-F16F-11CF-88CB-001111000030");

    internal static string[] GetHidPaths()
    {
        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (CM_Get_Device_Interface_List_SizeW(out uint size, in HidInterface, IntPtr.Zero, 0) != 0 || size < 2)
                break;
            var buffer = new char[size];
            var result = CM_Get_Device_Interface_ListW(in HidInterface, IntPtr.Zero, buffer, size, 0);
            if (result == 0)
                return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
            if (result != 0x1A)
                break;
        }
        return [];
    }

    internal static SafeFileHandle OpenHidHandle(string path, bool readOnly, bool overlapped = true) =>
        CreateFileW(path, readOnly ? GenericRead : GenericReadWrite, 3, IntPtr.Zero, 3,
            overlapped ? 0x40000000u : 0u, IntPtr.Zero);

    // Zero desired access permits querying HID metadata and Feature reports without conflicting
    // with exclusive system mouse/keyboard input drivers (mouclass/kbdclass).
    internal static SafeFileHandle OpenHidMetadataHandle(string path) =>
        CreateFileW(path, AccessMetadataOnly, 3, IntPtr.Zero, 3, 0u, IntPtr.Zero);

    internal static bool TryGetCaps(SafeFileHandle handle, out HidCaps caps)
    {
        caps = default;
        if (!HidD_GetPreparsedData(handle, out var data))
            return false;
        try { return HidP_GetCaps(data, out caps) == HidpStatusSuccess; }
        finally { HidD_FreePreparsedData(data); }
    }

    internal static bool TryGetCollectionInfo(SafeFileHandle handle, out HidCollectionInfo info)
    {
        info = default;
        if (!HidD_GetPreparsedData(handle, out var data))
            return false;
        try
        {
            if (HidP_GetCaps(data, out var caps) != HidpStatusSuccess)
                return false;

            var inputIds = CollectReportIds(data, HidpInput, caps.NumberInputValueCaps, caps.NumberInputButtonCaps);
            var outputIds = CollectReportIds(data, HidpOutput, caps.NumberOutputValueCaps, caps.NumberOutputButtonCaps);
            var featureIds = CollectReportIds(data, HidpFeature, caps.NumberFeatureValueCaps, caps.NumberFeatureButtonCaps);
            info = new HidCollectionInfo(caps.UsagePage, caps.Usage, caps.InputLength, caps.OutputLength, caps.FeatureLength,
                inputIds, outputIds, featureIds);
            return true;
        }
        finally
        {
            HidD_FreePreparsedData(data);
        }
    }

    private static byte[] CollectReportIds(IntPtr preparsedData, int reportType, ushort valueCount, ushort buttonCount)
    {
        var ids = new HashSet<byte>();
        if (valueCount > 0)
        {
            var entries = new HidReportCapEntry[valueCount];
            ushort count = valueCount;
            if (HidP_GetValueCaps(reportType, entries, ref count, preparsedData) == HidpStatusSuccess)
            {
                for (int i = 0; i < count && i < entries.Length; i++)
                    ids.Add(entries[i].ReportId);
            }
        }
        if (buttonCount > 0)
        {
            var entries = new HidReportCapEntry[buttonCount];
            ushort count = buttonCount;
            if (HidP_GetButtonCaps(reportType, entries, ref count, preparsedData) == HidpStatusSuccess)
            {
                for (int i = 0; i < count && i < entries.Length; i++)
                    ids.Add(entries[i].ReportId);
            }
        }
        return [.. ids];
    }

    internal static bool SetFeature(SafeFileHandle handle, byte[] buffer) =>
        HidD_SetFeature(handle, buffer, buffer.Length);

    internal static bool GetFeature(SafeFileHandle handle, byte[] buffer) =>
        HidD_GetFeature(handle, buffer, buffer.Length);

    // HIDP_CAPS is 64 bytes across x86/x64/ARM64.
    [StructLayout(LayoutKind.Explicit, Size = 64)]
    internal struct HidCaps
    {
        [FieldOffset(0)] public ushort Usage;
        [FieldOffset(2)] public ushort UsagePage;
        [FieldOffset(4)] public ushort InputLength;
        [FieldOffset(6)] public ushort OutputLength;
        [FieldOffset(8)] public ushort FeatureLength;
        [FieldOffset(46)] public ushort NumberInputButtonCaps;
        [FieldOffset(48)] public ushort NumberInputValueCaps;
        [FieldOffset(52)] public ushort NumberOutputButtonCaps;
        [FieldOffset(54)] public ushort NumberOutputValueCaps;
        [FieldOffset(58)] public ushort NumberFeatureButtonCaps;
        [FieldOffset(60)] public ushort NumberFeatureValueCaps;
    }

    // Both HIDP_VALUE_CAPS and HIDP_BUTTON_CAPS are 72 bytes with ReportID at offset 2.
    [StructLayout(LayoutKind.Explicit, Size = 72)]
    private struct HidReportCapEntry
    {
        [FieldOffset(2)] public byte ReportId;
    }

    internal readonly record struct HidCollectionInfo(
        ushort UsagePage,
        ushort Usage,
        ushort InputLength,
        ushort OutputLength,
        ushort FeatureLength,
        byte[] InputReportIds,
        byte[] OutputReportIds,
        byte[] FeatureReportIds)
    {
        public bool HasInputReportId(byte id) => InputReportIds is not null && Array.IndexOf(InputReportIds, id) >= 0;
        public bool HasOutputReportId(byte id) => OutputReportIds is not null && Array.IndexOf(OutputReportIds, id) >= 0;
        public bool HasFeatureReportId(byte id) => FeatureReportIds is not null && Array.IndexOf(FeatureReportIds, id) >= 0;
    }

    internal sealed class PassiveHidListener : IDisposable
    {
        private readonly CancellationTokenSource cts = new();
        private readonly Task worker;
        private int disposed;

        public PassiveHidListener(string[] paths, ushort usagePage, ushort? usage, int inputLength, Action<byte[]> onFrame)
            : this(token => RunAsync(paths, usagePage, usage, inputLength, onFrame, token))
        {
        }

        internal PassiveHidListener(Func<CancellationToken, Task> runLoop)
        {
            var token = cts.Token;
            worker = Task.Run(() => RunSafeAsync(runLoop, token));
        }

        public bool IsCompleted => worker.IsCompleted;

        internal Task Completion => worker;

        private static async Task RunSafeAsync(Func<CancellationToken, Task> runLoop, CancellationToken token)
        {
            if (token.IsCancellationRequested)
                return;
            try
            {
                await runLoop(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        }

        private static async Task RunAsync(string[] paths, ushort usagePage, ushort? usage, int inputLength,
            Action<byte[]> onFrame, CancellationToken token)
        {
            foreach (var path in paths)
            {
                if (token.IsCancellationRequested)
                    return;

                using var handle = OpenHidHandle(path, readOnly: true, overlapped: true);
                if (handle.IsInvalid || !TryGetCaps(handle, out var caps) || caps.UsagePage != usagePage ||
                    (usage.HasValue && caps.Usage != usage) || caps.InputLength != inputLength)
                    continue;

                try
                {
                    using var stream = new FileStream(handle, FileAccess.Read, 1, isAsync: true);
                    var buffer = new byte[inputLength];
                    while (!token.IsCancellationRequested)
                    {
                        int read = await stream.ReadAsync(buffer, token).ConfigureAwait(false);
                        if (read <= 0)
                            break;
                        if (read == inputLength)
                            onFrame(buffer);
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                return;
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
                return;
            try { cts.Cancel(); }
            catch (ObjectDisposedException) { }
            _ = worker.ContinueWith(_ => cts.Dispose(), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        }
    }

    [DllImport("cfgmgr32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_Interface_List_SizeW(out uint size, in Guid classGuid, IntPtr id, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_Interface_ListW(in Guid classGuid, IntPtr id, [Out] char[] buffer, uint size, uint flags);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string file, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);

    [DllImport("hid.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetPreparsedData(SafeFileHandle handle, out IntPtr data);

    [DllImport("hid.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_FreePreparsedData(IntPtr data);

    [DllImport("hid.dll", ExactSpelling = true)]
    private static extern int HidP_GetCaps(IntPtr data, out HidCaps caps);

    [DllImport("hid.dll", ExactSpelling = true)]
    private static extern int HidP_GetValueCaps(int reportType, [Out] HidReportCapEntry[] valueCaps, ref ushort valueCapsLength, IntPtr preparsedData);

    [DllImport("hid.dll", ExactSpelling = true)]
    private static extern int HidP_GetButtonCaps(int reportType, [Out] HidReportCapEntry[] buttonCaps, ref ushort buttonCapsLength, IntPtr preparsedData);

    [DllImport("hid.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_SetFeature(SafeFileHandle handle, byte[] buffer, int length);

    [DllImport("hid.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool HidD_GetFeature(SafeFileHandle handle, [In, Out] byte[] buffer, int length);
}
