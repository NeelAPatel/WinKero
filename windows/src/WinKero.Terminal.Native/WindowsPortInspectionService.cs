using System.Net;
using System.Runtime.InteropServices;

namespace WinKero.Terminal.Native;

public sealed record ListeningPortInfo(int Port, int ProcessId, string Protocol, string Address)
{
    public Uri LocalhostUri => new($"http://localhost:{Port}/");
}

public static class WindowsPortInspectionService
{
    private const int AfInet = 2;
    private const int AfInet6 = 23;
    private const int ErrorInsufficientBuffer = 122;
    private const int TcpTableOwnerPidListener = 3;
    private const uint MibTcpStateListen = 2;

    public static IReadOnlyList<ListeningPortInfo> GetListeningPorts(IEnumerable<int> processIds)
    {
        if (!OperatingSystem.IsWindows()) return [];
        var pids = processIds.ToHashSet();
        if (pids.Count == 0) return [];
        var result = new List<ListeningPortInfo>();
        ReadV4(pids, result);
        ReadV6(pids, result);
        return result.DistinctBy(p => (p.Port, p.ProcessId, p.Protocol, p.Address)).OrderBy(p => p.Port).ThenBy(p => p.ProcessId).ToArray();
    }

    private static void ReadV4(HashSet<int> pids, List<ListeningPortInfo> result)
    {
        foreach (var row in GetRows<TcpRowOwnerPid>(AfInet))
        {
            var pid = checked((int)row.OwningPid);
            if (row.State != MibTcpStateListen || !pids.Contains(pid)) continue;
            result.Add(new(DecodePort(row.LocalPort), pid, "TCP", new IPAddress(row.LocalAddr).ToString()));
        }
    }

    private static void ReadV6(HashSet<int> pids, List<ListeningPortInfo> result)
    {
        foreach (var row in GetRows<Tcp6RowOwnerPid>(AfInet6))
        {
            var pid = checked((int)row.OwningPid);
            if (row.State != MibTcpStateListen || !pids.Contains(pid)) continue;
            var address = row.LocalAddr is { Length: 16 } bytes ? new IPAddress(bytes, row.LocalScopeId).ToString() : "::";
            result.Add(new(DecodePort(row.LocalPort), pid, "TCP6", address));
        }
    }

    private static IReadOnlyList<T> GetRows<T>(int family) where T : struct
    {
        var size = 0;
        var status = GetExtendedTcpTable(IntPtr.Zero, ref size, false, family, TcpTableOwnerPidListener, 0);
        if (status != ErrorInsufficientBuffer || size <= 4) return [];
        var buffer = Marshal.AllocHGlobal(size);
        try
        {
            status = GetExtendedTcpTable(buffer, ref size, false, family, TcpTableOwnerPidListener, 0);
            if (status != 0) return [];
            var count = Marshal.ReadInt32(buffer);
            var rowSize = Marshal.SizeOf<T>();
            var result = new List<T>(Math.Max(0, count));
            var start = IntPtr.Add(buffer, 4);
            for (var i = 0; i < count; i++) result.Add(Marshal.PtrToStructure<T>(IntPtr.Add(start, i * rowSize)));
            return result;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    private static int DecodePort(uint networkPort)
    {
        var bytes = BitConverter.GetBytes(networkPort);
        return (bytes[0] << 8) | bytes[1];
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TcpRowOwnerPid { public uint State, LocalAddr, LocalPort, RemoteAddr, RemotePort, OwningPid; }

    [StructLayout(LayoutKind.Sequential)]
    private struct Tcp6RowOwnerPid
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] LocalAddr;
        public uint LocalScopeId, LocalPort;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] RemoteAddr;
        public uint RemoteScopeId, RemotePort, State, OwningPid;
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern int GetExtendedTcpTable(IntPtr table, ref int size, [MarshalAs(UnmanagedType.Bool)] bool order, int ipVersion, int tableClass, uint reserved);
}
