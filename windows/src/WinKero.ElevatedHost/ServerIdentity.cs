using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WinKero.ElevatedHost;

internal static class ServerIdentity
{
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);

    public static bool TryGetServerProcessId(SafePipeHandle pipe, out int pid)
    {
        var ok = GetNamedPipeServerProcessId(pipe, out var value);
        pid = ok ? checked((int)value) : 0;
        return ok;
    }
}
