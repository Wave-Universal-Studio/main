using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WaveStudio.Audio.Engine;

internal static class NativeBrowserProcessTree
{
    private const uint SnapProcess = 0x00000002;
    private const int NoMoreFiles = 18;

    public static Func<uint, bool?> Read(uint root, long rootStartUtcTicks)
    {
        long observedAt = DateTime.UtcNow.Ticks;
        using var snapshot = CreateToolhelp32Snapshot(SnapProcess, 0);
        if (snapshot.IsInvalid) throw new Win32Exception(Marshal.GetLastPInvokeError());
        var entry = new ProcessEntry { Size = (uint)Marshal.SizeOf<ProcessEntry>() };
        if (!Process32FirstW(snapshot, ref entry)) throw new Win32Exception(Marshal.GetLastPInvokeError());

        var parents = new Dictionary<uint, uint>();
        var names = new Dictionary<uint, string>();
        do
        {
            parents.Add(entry.Id, entry.ParentId);
            names.Add(entry.Id, entry.ExecutableName);
        }
        while (Process32NextW(snapshot, ref entry));
        int error = Marshal.GetLastPInvokeError();
        if (error != NoMoreFiles) throw new Win32Exception(error);

        if (!names.TryGetValue(root, out string? rootName)) return _ => null;
        var cache = new Dictionary<uint, bool?>();
        return pid =>
        {
            if (cache.TryGetValue(pid, out bool? belongs)) return belongs;
            if (!names.TryGetValue(pid, out string? name)) belongs = null;
            else if (!StringComparer.OrdinalIgnoreCase.Equals(name, rootName)) belongs = false;
            else
            {
                // O nome só indica ambiguidade. A admissão depende do parentesco e dos horários.
                belongs = BelongsTo(root, rootStartUtcTicks, pid, observedAt, parents, ReadStart) ? true : null;
            }
            cache.Add(pid, belongs);
            return belongs;
        };
    }

    internal static bool BelongsTo(uint root, long rootStartUtcTicks, uint pid, long observedAt,
        IReadOnlyDictionary<uint, uint> parents, Func<uint, long?> readStart)
    {
        long? childStarted = null;
        while (pid != 0 && parents.TryGetValue(pid, out uint parent))
        {
            if (readStart(pid) is not long started || started <= 0 || started > observedAt ||
                (childStarted is long child && started >= child))
                return false;
            if (pid == root) return started == rootStartUtcTicks;
            childStarted = started;
            pid = parent;
        }
        return false;
    }

    private static long? ReadStart(uint pid)
    {
        if (pid > int.MaxValue) return null;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.HasExited ? null : process.StartTime.ToUniversalTime().Ticks;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
        {
            return null;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ProcessEntry
    {
        public uint Size, Usage, Id;
        public nuint DefaultHeapId;
        public uint ModuleId, Threads, ParentId;
        public int Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ExecutableName;
    }

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    private static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint processId);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32FirstW(SafeFileHandle snapshot, ref ProcessEntry entry);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Process32NextW(SafeFileHandle snapshot, ref ProcessEntry entry);
}
