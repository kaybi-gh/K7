using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace K7.Server.Application.Services;

/// <summary>What the whole machine uses, and what the programs K7 started use (FFmpeg above all).</summary>
public interface IMachineMetricsReader
{
    MachineReading Read();
}

/// <param name="ProcessorCount">Processors of the machine, not the ones a container is limited to.</param>
/// <param name="Cpu">Processor time since the machine started. Null when the system does not give it.</param>
/// <param name="Memory">Null when the system does not give it.</param>
/// <param name="MemoryLimitBytes">Limit set on the container, null without one.</param>
public sealed record MachineReading(
    int ProcessorCount,
    CpuTicks? Cpu,
    MemoryBytes? Memory,
    long? MemoryLimitBytes,
    IReadOnlyList<ChildProcessReading> Children)
{
    public static readonly MachineReading Unknown = new(Environment.ProcessorCount, null, null, null, []);
}

public readonly record struct CpuTicks(ulong Busy, ulong Total);

public readonly record struct MemoryBytes(long Used, long Total);

public readonly record struct ChildProcessReading(int Id, TimeSpan CpuTime, long MemoryBytes);

public sealed class MachineMetricsReader : IMachineMetricsReader
{
    // The kernel always reports process times in hundredths of a second.
    private const double TicksPerSecond = 100;

    private static readonly string[] MediaPrograms = ["ffmpeg", "ffprobe", "fpcalc"];

    public MachineReading Read()
    {
        try
        {
            if (OperatingSystem.IsLinux())
                return ReadLinux();

            if (OperatingSystem.IsWindows())
                return ReadWindows();
        }
        catch (Exception)
        {
            // The dashboard then shows K7 alone.
        }

        return MachineReading.Unknown;
    }

    internal static (CpuTicks? Ticks, int ProcessorCount) ParseCpu(string stat)
    {
        CpuTicks? ticks = null;
        var processors = 0;
        foreach (var line in stat.Split('\n'))
        {
            if (!line.StartsWith("cpu", StringComparison.Ordinal))
                continue;

            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields[0] != "cpu")
            {
                processors++;
                continue;
            }

            // user nice system idle iowait irq softirq steal: the guest times that follow are already in user.
            var values = fields.Skip(1).Take(8).Select(v => ulong.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            if (values.Length < 4)
                continue;

            var total = values.Aggregate(0UL, (sum, value) => sum + value);
            var idle = values[3] + (values.Length > 4 ? values[4] : 0);
            ticks = new CpuTicks(total - idle, total);
        }

        return (ticks, processors);
    }

    internal static MemoryBytes? ParseMemory(string memInfo)
    {
        long? total = null;
        long? available = null;
        foreach (var line in memInfo.Split('\n'))
        {
            if (line.StartsWith("MemTotal:", StringComparison.Ordinal))
                total = ParseKilobytes(line);
            else if (line.StartsWith("MemAvailable:", StringComparison.Ordinal))
                available = ParseKilobytes(line);
        }

        return total is > 0 && available is not null
            ? new MemoryBytes(total.Value - available.Value, total.Value)
            : null;
    }

    internal static (int ParentId, ChildProcessReading Reading)? ParseProcess(int id, string stat, long pageSize)
    {
        // The name is between parentheses and can hold spaces: read after it.
        var end = stat.LastIndexOf(')');
        if (end < 0)
            return null;

        var fields = stat[(end + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (fields.Length < 22)
            return null;

        var ticks = long.Parse(fields[11], CultureInfo.InvariantCulture) + long.Parse(fields[12], CultureInfo.InvariantCulture);
        var pages = long.Parse(fields[21], CultureInfo.InvariantCulture);
        return (
            int.Parse(fields[1], CultureInfo.InvariantCulture),
            new ChildProcessReading(id, TimeSpan.FromSeconds(ticks / TicksPerSecond), pages * pageSize));
    }

    internal static IReadOnlyList<ChildProcessReading> FindDescendants(
        int rootId,
        IReadOnlyList<(int ParentId, ChildProcessReading Reading)> processes)
    {
        var byParent = processes.ToLookup(p => p.ParentId, p => p.Reading);
        var found = new List<ChildProcessReading>();
        var parents = new Queue<int>([rootId]);
        while (parents.TryDequeue(out var parent))
        {
            foreach (var child in byParent[parent])
            {
                found.Add(child);
                parents.Enqueue(child.Id);
            }
        }

        return found;
    }

    private static long ParseKilobytes(string line) =>
        long.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1], CultureInfo.InvariantCulture) * 1024;

    private static MachineReading ReadLinux()
    {
        var (ticks, processors) = ParseCpu(File.ReadAllText("/proc/stat"));
        return new MachineReading(
            processors > 0 ? processors : Environment.ProcessorCount,
            ticks,
            ParseMemory(File.ReadAllText("/proc/meminfo")),
            ReadMemoryLimit("/sys/fs/cgroup/memory.max") ?? ReadMemoryLimit("/sys/fs/cgroup/memory/memory.limit_in_bytes"),
            FindDescendants(Environment.ProcessId, ReadLinuxProcesses()));
    }

    private static long? ReadMemoryLimit(string path) =>
        File.Exists(path) && long.TryParse(File.ReadAllText(path).Trim(), CultureInfo.InvariantCulture, out var limit) ? limit : null;

    private static List<(int ParentId, ChildProcessReading Reading)> ReadLinuxProcesses()
    {
        var processes = new List<(int, ChildProcessReading)>();
        foreach (var folder in Directory.EnumerateDirectories("/proc"))
        {
            if (!int.TryParse(Path.GetFileName(folder), CultureInfo.InvariantCulture, out var id))
                continue;

            try
            {
                if (ParseProcess(id, File.ReadAllText($"{folder}/stat"), Environment.SystemPageSize) is { } process)
                    processes.Add(process);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // It ended since it was listed.
            }
        }

        return processes;
    }

    private static MachineReading ReadWindows()
    {
        CpuTicks? ticks = GetSystemTimes(out var idle, out var kernel, out var user)
            ? new CpuTicks(kernel + user - idle, kernel + user)
            : null;

        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        MemoryBytes? memory = GlobalMemoryStatusEx(ref status)
            ? new MemoryBytes((long)(status.TotalPhysical - status.AvailablePhysical), (long)status.TotalPhysical)
            : null;

        return new MachineReading(Environment.ProcessorCount, ticks, memory, null, ReadWindowsChildren());
    }

    private static List<ChildProcessReading> ReadWindowsChildren()
    {
        var children = new List<ChildProcessReading>();
        foreach (var process in MediaPrograms.SelectMany(Process.GetProcessesByName))
        {
            using (process)
            {
                try
                {
                    if (GetWindowsParentId(process) == Environment.ProcessId)
                        children.Add(new ChildProcessReading(process.Id, process.TotalProcessorTime, process.WorkingSet64));
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // It ended since it was listed, or belongs to another account.
                }
            }
        }

        return children;
    }

    private static int? GetWindowsParentId(Process process)
    {
        var information = new ProcessInformation();
        var status = NtQueryInformationProcess(process.Handle, 0, ref information, Marshal.SizeOf<ProcessInformation>(), out _);
        return status == 0 ? (int)information.ParentId : null;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out ulong idleTime, out ulong kernelTime, out ulong userTime);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [DllImport("ntdll.dll")]
    private static extern int NtQueryInformationProcess(
        IntPtr process,
        int informationClass,
        ref ProcessInformation information,
        int informationLength,
        out int returnLength);

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr ExitStatus;
        public IntPtr PebBaseAddress;
        public IntPtr AffinityMask;
        public IntPtr BasePriority;
        public IntPtr UniqueId;
        public IntPtr ParentId;
    }
}
