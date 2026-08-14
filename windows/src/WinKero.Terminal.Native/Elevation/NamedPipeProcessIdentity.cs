using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WinKero.Terminal.Native.Elevation;

internal static class NamedPipeProcessIdentity
{
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint clientProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);

    public static bool TryGetClientProcessId(SafePipeHandle pipe, out int pid)
    {
        var ok = GetNamedPipeClientProcessId(pipe, out var value);
        pid = ok ? checked((int)value) : 0;
        return ok;
    }

    public static bool TryGetServerProcessId(SafePipeHandle pipe, out int pid)
    {
        var ok = GetNamedPipeServerProcessId(pipe, out var value);
        pid = ok ? checked((int)value) : 0;
        return ok;
    }
}
