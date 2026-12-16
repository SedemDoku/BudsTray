using System.Runtime.InteropServices;

namespace BudsTray.Core.Transport;

public sealed record PairedBuds(ulong Address, string Name, bool Connected);

/// <summary>Finds paired buds through the Windows Bluetooth API (bthprops.cpl), without a radio inquiry.</summary>
public static class PairedDevices
{
    public const string DefaultName = "REDMI Buds 6 Pro";

    public static IReadOnlyList<PairedBuds> Find(string namePrefix = DefaultName)
    {
        var all = new List<PairedBuds>();
        var search = new SearchParams
        {
            Size = (uint)Marshal.SizeOf<SearchParams>(),
            ReturnAuthenticated = 1,
            ReturnRemembered = 1,
            ReturnConnected = 1,
            ReturnUnknown = 0,
            IssueInquiry = 0,
        };
        var info = new DeviceInfo { Size = (uint)Marshal.SizeOf<DeviceInfo>() };
        var handle = BluetoothFindFirstDevice(ref search, ref info);
        if (handle == IntPtr.Zero) return all;
        try
        {
            do
            {
                if (info.Name.StartsWith(namePrefix, StringComparison.OrdinalIgnoreCase))
                    all.Add(new PairedBuds(info.Address, info.Name, info.Connected != 0));
                info = new DeviceInfo { Size = (uint)Marshal.SizeOf<DeviceInfo>() };
            } while (BluetoothFindNextDevice(handle, ref info));
        }
        finally
        {
            BluetoothFindDeviceClose(handle);
        }
        // Connected buds first.
        return all.OrderByDescending(b => b.Connected).ToList();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SearchParams
    {
        public uint Size;
        public int ReturnAuthenticated;
        public int ReturnRemembered;
        public int ReturnUnknown;
        public int ReturnConnected;
        public int IssueInquiry;
        public byte TimeoutMultiplier;
        public IntPtr Radio;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SystemTime
    {
        public ushort Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DeviceInfo
    {
        public uint Size;
        public ulong Address;
        public uint ClassOfDevice;
        public int Connected;
        public int Remembered;
        public int Authenticated;
        public SystemTime LastSeen;
        public SystemTime LastUsed;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 248)]
        public string Name;
    }

    [DllImport("bthprops.cpl", SetLastError = true)]
    private static extern IntPtr BluetoothFindFirstDevice(ref SearchParams search, ref DeviceInfo info);

    [DllImport("bthprops.cpl", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindNextDevice(IntPtr find, ref DeviceInfo info);

    [DllImport("bthprops.cpl", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool BluetoothFindDeviceClose(IntPtr find);
}
