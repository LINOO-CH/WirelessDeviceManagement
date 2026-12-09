using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace WirelessDeviceManagement;

internal static class WindowsDeviceApi
{
    private const uint AllClassesPresent = 0x00000004 | 0x00000002;
    private const int NoMoreItems = 259;
    private const uint StringProperty = 0x12;
    private const uint StringListProperty = 0x2012;
    private const uint ByteProperty = 0x03;
    private const uint UInt32Property = 0x07;
    private const uint GuidProperty = 0x0D;

    private static readonly PropertyKey DisplayName = new(new Guid("b725f130-47ef-101a-a5f1-02608c9eebac"), 10);
    private static readonly PropertyKey ProductName = new(new Guid("540b947e-8b40-45bc-a8a2-6a0b894cbda2"), 4);
    private static readonly PropertyKey HardwareIds = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 3);
    private static readonly PropertyKey CompatibleIds = new(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 4);
    private static readonly PropertyKey InstanceId = new(new Guid("78c34fc8-104a-4aca-9ea4-524d52996e57"), 256);
    private static readonly PropertyKey ContainerId = new(new Guid("8c7ed206-3f8a-4827-b3ab-ae9e1faefc6c"), 2);
    // System.Devices.BatteryLife (PKEY_Devices_BatteryLife): {49CD1F76-5626-4B17-A4E8-18B4AA1A2213}, 10
    private static readonly PropertyKey StandardBatteryLife = new(new Guid("49cd1f76-5626-4b17-a4e8-18b4aa1a2213"), 10);
    private static readonly PropertyKey ReportedBattery = new(new Guid("104ea319-6ee2-4701-bd47-8ddbf425bbe5"), 2);

    internal readonly record struct PresentDevice(uint Instance, Guid Class, string Id);

    internal static List<PresentDevice> EnumeratePresentDevices()
    {
        var result = new List<PresentDevice>();
        var set = SetupDiGetClassDevsW(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, AllClassesPresent);
        if (set == new IntPtr(-1))
            throw new Win32Exception(Marshal.GetLastWin32Error());

        try
        {
            for (uint index = 0; ; index++)
            {
                var device = new DeviceInfo { Size = Marshal.SizeOf<DeviceInfo>() };
                if (!SetupDiEnumDeviceInfo(set, index, ref device))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error != NoMoreItems)
                        throw new Win32Exception(error);
                    break;
                }

                if (GetInstanceId(device.Instance) is string id)
                    result.Add(new PresentDevice(device.Instance, device.Class, id));
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }

        return result;
    }

    internal static uint? FindUsbDeviceForInterface(string path)
    {
        var buffer = new byte[512];
        uint length = (uint)buffer.Length;
        if (CM_Get_Device_Interface_PropertyW(path, in InstanceId, out uint type, buffer, ref length, 0) != 0 ||
            type != StringProperty)
            return null;
        var id = Encoding.Unicode.GetString(buffer, 0, (int)length).TrimEnd('\0');
        return CM_Locate_DevNodeW(out uint instance, id, 0) == 0 ? FindPhysicalUsbDevice(instance, id) : null;
    }

    internal static uint? FindPhysicalUsbDevice(uint instance, string id)
    {
        while (true)
        {
            if (IsUsbRoot(id))
                return instance;
            if (id.StartsWith("BTH", StringComparison.OrdinalIgnoreCase) ||
                CM_Get_Parent(out instance, instance, 0) != 0)
                return null;
            if (GetInstanceId(instance) is not string parentId)
                return null;
            id = parentId;
        }
    }

    private static bool IsUsbRoot(string id) => id.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase) &&
        !id.Contains("&MI_", StringComparison.OrdinalIgnoreCase);

    internal static string? GetInstanceId(uint instance)
    {
        var id = new StringBuilder(200);
        return CM_Get_Device_IDW(instance, id, id.Capacity, 0) == 0 ? id.ToString() : null;
    }

    internal static string? GetUsbProductName(uint instance) => GetString(instance, ProductName);

    internal static string? GetDisplayName(uint instance) => GetString(instance, DisplayName);

    internal static int? GetBattery(uint instance) =>
        GetBatteryProperty(instance, StandardBatteryLife) ?? GetBatteryProperty(instance, ReportedBattery);

    internal static int? ParseBatteryProperty(uint type, ReadOnlySpan<byte> data) => (type, data.Length) switch
    {
        (ByteProperty, >= 1) when data[0] <= 100 => data[0],
        (UInt32Property, >= 4) when BitConverter.ToUInt32(data) <= 100 => BitConverter.ToInt32(data),
        _ => null,
    };

    private static int? GetBatteryProperty(uint instance, PropertyKey key)
    {
        var buffer = new byte[4];
        uint size = (uint)buffer.Length;
        if (CM_Get_DevNode_PropertyW(instance, in key, out uint type, buffer, ref size, 0) != 0)
            return null;

        return ParseBatteryProperty(type, buffer.AsSpan(0, (int)Math.Min(size, (uint)buffer.Length)));
    }

    internal static string[] GetHardwareAndCompatibleIds(uint instance)
    {
        var hardware = GetStringList(instance, HardwareIds);
        var compatible = GetStringList(instance, CompatibleIds);
        if (hardware.Length == 0)
            return compatible;
        if (compatible.Length == 0)
            return hardware;

        var merged = new string[hardware.Length + compatible.Length];
        hardware.CopyTo(merged, 0);
        compatible.CopyTo(merged, hardware.Length);
        return merged;
    }

    internal static Guid? GetContainerId(uint instance)
    {
        var buffer = new byte[16];
        uint size = (uint)buffer.Length;
        if (CM_Get_DevNode_PropertyW(instance, in ContainerId, out uint type, buffer, ref size, 0) != 0 ||
            type != GuidProperty || size != buffer.Length)
            return null;
        var container = new Guid(buffer);
        return container == Guid.Empty ? null : container;
    }

    private static string? GetString(uint device, PropertyKey key)
    {
        var buffer = new byte[1024];
        uint size = (uint)buffer.Length;
        if (CM_Get_DevNode_PropertyW(device, in key, out uint type, buffer, ref size, 0) != 0 || type != StringProperty)
            return null;
        var value = Encoding.Unicode.GetString(buffer, 0, (int)size).TrimEnd('\0').Trim();
        return value.Length == 0 ? null : value;
    }

    private static string[] GetStringList(uint device, PropertyKey key)
    {
        var buffer = new byte[4096];
        uint size = (uint)buffer.Length;
        if (CM_Get_DevNode_PropertyW(device, in key, out uint type, buffer, ref size, 0) != 0 || type != StringListProperty || size < 2)
            return [];
        return Encoding.Unicode.GetString(buffer, 0, (int)Math.Min(size, (uint)buffer.Length))
            .Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct PropertyKey(Guid Format, uint Id);

    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfo
    {
        public int Size;
        public Guid Class;
        public uint Instance;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevsW(IntPtr classGuid, IntPtr enumerator, IntPtr window, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiEnumDeviceInfo(IntPtr set, uint index, ref DeviceInfo info);

    [DllImport("setupapi.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [DllImport("cfgmgr32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_IDW(uint device, StringBuilder buffer, int count, uint flags);

    [DllImport("cfgmgr32.dll")]
    private static extern uint CM_Get_Parent(out uint parent, uint device, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint CM_Locate_DevNodeW(out uint device, string instanceId, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint CM_Get_Device_Interface_PropertyW(string deviceInterface, in PropertyKey key, out uint type,
        [Out] byte[] buffer, ref uint length, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    private static extern uint CM_Get_DevNode_PropertyW(uint device, in PropertyKey key, out uint type,
        [Out] byte[] buffer, ref uint length, uint flags);
}
