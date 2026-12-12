using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace DesktopPanel;

internal static class Wifi
{
    internal sealed record Network(Guid Interface, string Name, string Profile, uint Quality, bool Current, bool Connectable, uint BssType, bool Secure);
    internal sealed record Snapshot(bool Adapter, bool Connected, string? Name, IReadOnlyList<Network> Networks, uint Error);
    private const int HeaderSize = 8;

    public static Snapshot Read(bool detailed, bool scan)
    {
        uint opened = WlanOpenHandle(2, 0, out _, out nint handle);
        if (opened != 0)
            return new Snapshot(false, false, null, [], opened);

        try
        {
            uint result = WlanEnumInterfaces(handle, 0, out nint list);
            if (result != 0)
                return new Snapshot(false, false, null, [], result);
            try
            {
                var adapters = Items<InterfaceInfo>(list).ToArray();
                var connected = adapters.Any(adapter => adapter.State == 1);
                var networks = new List<Network>();
                uint error = 0;
                foreach (var adapter in adapters)
                {
                    if (scan)
                    {
                        uint scanResult = WlanScan(handle, adapter.Id, 0, 0, 0);
                        if (scanResult != 0)
                            error = scanResult;
                    }

                    if (!detailed && adapter.State != 1)
                        continue;

                    result = WlanGetAvailableNetworkList(handle, adapter.Id, 0, 0, out nint entries);
                    if (result != 0)
                    {
                        error = result;
                        continue;
                    }

                    try
                    {
                        foreach (var entry in Items<AvailableNetwork>(entries))
                        {
                            string name = Encoding.UTF8.GetString(entry.Ssid.Value, 0, (int)Math.Min(entry.Ssid.Length, 32));
                            if (name.Length == 0 || (!detailed && (entry.Flags & 1) == 0))
                                continue;
                            networks.Add(new Network(adapter.Id, name, entry.Profile, entry.Quality, (entry.Flags & 1) != 0,
                                entry.Connectable != 0, entry.BssType, entry.Secure != 0));
                        }
                    }
                    finally { WlanFreeMemory(entries); }
                }

                var visible = networks.OrderByDescending(network => network.Current)
                    .ThenByDescending(network => network.Profile.Length > 0)
                    .ThenByDescending(network => network.Quality)
                    .DistinctBy(network => network.Name).ToArray();
                return new Snapshot(adapters.Length > 0, connected, visible.FirstOrDefault(network => network.Current)?.Name, visible, error);
            }
            finally { WlanFreeMemory(list); }
        }
        finally { WlanCloseHandle(handle, 0); }
    }

    public static uint Connect(Network network)
    {
        uint result = WlanOpenHandle(2, 0, out _, out nint handle);
        if (result != 0)
            return result;
        try
        {
            var options = new Connection { Profile = network.Profile, BssType = network.BssType };
            return WlanConnect(handle, network.Interface, ref options, 0);
        }
        finally { WlanCloseHandle(handle, 0); }
    }

    private static IEnumerable<T> Items<T>(nint list) where T : struct
    {
        int count = Marshal.ReadInt32(list);
        int size = Marshal.SizeOf<T>();
        for (int index = 0; index < count; index++)
            yield return Marshal.PtrToStructure<T>(list + HeaderSize + size * index);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct InterfaceInfo
    {
        public Guid Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
        public uint State;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Ssid
    {
        public uint Length;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Value;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AvailableNetwork
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Profile;
        public Ssid Ssid;
        public uint BssType, BssidCount, Connectable, NotConnectableReason, PhyTypeCount;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public uint[] PhyTypes;
        public uint MorePhyTypes, Quality, Secure, Authentication, Cipher, Flags, Reserved;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Connection
    {
        public uint Mode;
        [MarshalAs(UnmanagedType.LPWStr)] public string Profile;
        public nint Ssid, DesiredBssids;
        public uint BssType, Flags;
    }

    [DllImport("wlanapi.dll")] private static extern uint WlanOpenHandle(uint version, nint reserved, out uint negotiated, out nint handle);
    [DllImport("wlanapi.dll")] private static extern uint WlanCloseHandle(nint handle, nint reserved);
    [DllImport("wlanapi.dll")] private static extern uint WlanEnumInterfaces(nint handle, nint reserved, out nint list);
    [DllImport("wlanapi.dll")] private static extern uint WlanGetAvailableNetworkList(nint handle, in Guid id, uint flags, nint reserved, out nint list);
    [DllImport("wlanapi.dll")] private static extern uint WlanScan(nint handle, in Guid id, nint ssid, nint data, nint reserved);
    [DllImport("wlanapi.dll")] private static extern uint WlanConnect(nint handle, in Guid id, ref Connection parameters, nint reserved);
    [DllImport("wlanapi.dll")] private static extern void WlanFreeMemory(nint memory);
}
