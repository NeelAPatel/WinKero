using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace WinKero.Terminal.Native;

public sealed record TerminalProcessInfo(int ProcessId, int ParentProcessId, string Name, string? ExecutablePath, double? CpuPercent, long WorkingSetBytes);

public sealed class WindowsProcessTreeService
{
    private readonly Dictionary<int, (TimeSpan Cpu, DateTimeOffset At)> _cpuSamples = [];

    public IReadOnlyList<TerminalProcessInfo> GetDescendants(int rootProcessId)
    {
        if (!OperatingSystem.IsWindows()) return [];
        var parents = SnapshotParents();
        var descendants = new HashSet<int>();
        var frontier = new Queue<int>();
        frontier.Enqueue(rootProcessId);
        while (frontier.Count > 0)
        {
            var parent = frontier.Dequeue();
            foreach (var (pid, ppid) in parents)
            {
                if (ppid != parent || pid == rootProcessId || !descendants.Add(pid)) continue;
                frontier.Enqueue(pid);
            }
        }

        var now = DateTimeOffset.UtcNow;
        var result = new List<TerminalProcessInfo>();
        foreach (var pid in descendants)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.HasExited) continue;
                var cpu = process.TotalProcessorTime;
                double? percent = null;
                if (_cpuSamples.TryGetValue(pid, out var previous))
                {
                    var elapsed = (now - previous.At).TotalSeconds;
                    if (elapsed > 0) percent = Math.Clamp((cpu - previous.Cpu).TotalSeconds / elapsed / Environment.ProcessorCount * 100.0, 0, 100);
                }
                _cpuSamples[pid] = (cpu, now);
                string? path = null;
                try { path = process.MainModule?.FileName; } catch { }
                result.Add(new(pid, parents.GetValueOrDefault(pid), process.ProcessName, path, percent, process.WorkingSet64));
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception) { }
        }
        foreach (var stale in _cpuSamples.Keys.Where(p => !descendants.Contains(p)).ToArray()) _cpuSamples.Remove(stale);
        return result.OrderBy(p => p.ProcessId).ToArray();
    }

    public async Task<bool> TerminateAsync(int processId, bool force, CancellationToken cancellationToken = default)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            if (process.HasExited) return true;
            if (!force && process.CloseMainWindow())
            {
                try { await process.WaitForExitAsync(cancellationToken).WaitAsync(TimeSpan.FromSeconds(3), cancellationToken); return true; }
                catch (TimeoutException) { return false; }
            }
            if (force) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(cancellationToken); return true; }
            return false;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception) { return false; }
    }

    private static Dictionary<int, int> SnapshotParents()
    {
        const uint Th32csSnapProcess = 0x00000002;
        var snapshot = CreateToolhelp32Snapshot(Th32csSnapProcess, 0);
        if (snapshot == new IntPtr(-1)) return [];
        try
        {
            var entry = new ProcessEntry32 { Size = (uint)Marshal.SizeOf<ProcessEntry32>() };
            var result = new Dictionary<int, int>();
            if (!Process32First(snapshot, ref entry)) return result;
            do { result[checked((int)entry.ProcessId)] = checked((int)entry.ParentProcessId); entry.Size = (uint)Marshal.SizeOf<ProcessEntry32>(); }
            while (Process32Next(snapshot, ref entry));
            return result;
        }
        finally { CloseHandle(snapshot); }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry32
    {
        public uint Size, Usage, ProcessId;
        public IntPtr DefaultHeapId;
        public uint ModuleId, Threads, ParentProcessId;
        public int BasePriority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string ExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint processId);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool Process32First(IntPtr snapshot, ref ProcessEntry32 entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool Process32Next(IntPtr snapshot, ref ProcessEntry32 entry);
    [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(IntPtr handle);
}
