using System.Collections.Concurrent;
using System.Diagnostics;
using K7.Shared.Dtos;

namespace K7.Server.Application.Services;

public interface IServerMetricsCollector
{
    void RecordSample(double networkMbps);
    ServerMetricsHistoryDto GetHistory();
    ServerMetricsSnapshotDto GetCurrentSnapshot(double networkMbps);
    void PrimeCpuBaseline();
}

public sealed class ServerMetricsCollector(
    IActiveStreamTracker activeStreamTracker,
    IHubPresenceTracker hubPresenceTracker,
    IServerDiskMetricsProvider diskMetricsProvider,
    IMachineMetricsReader machineReader) : IServerMetricsCollector
{
    private const int MaxSnapshots = 72;
    private static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(5);
    private readonly ConcurrentQueue<ServerMetricsSnapshotDto> _history = new();
    private readonly Process _process = Process.GetCurrentProcess();
    private readonly DateTime _processStartUtc = DateTime.UtcNow;
    private DateTime _lastSampleAt = DateTime.MinValue;
    private readonly object _lock = new();
    private CpuSample? _lastCpu;

    public void PrimeCpuBaseline()
    {
        lock (_lock)
        {
            _process.Refresh();
            _lastCpu = CpuSample.From(DateTime.UtcNow, _process.TotalProcessorTime, machineReader.Read());
        }
    }

    public void RecordSample(double networkMbps)
    {
        var now = DateTime.UtcNow;
        if (now - _lastSampleAt < SampleInterval)
            return;

        _lastSampleAt = now;
        var snapshot = GetCurrentSnapshot(networkMbps);
        _history.Enqueue(snapshot);

        while (_history.Count > MaxSnapshots && _history.TryDequeue(out _))
        {
        }
    }

    public ServerMetricsHistoryDto GetHistory() =>
        new() { Snapshots = _history.ToArray() };

    public ServerMetricsSnapshotDto GetCurrentSnapshot(double networkMbps)
    {
        MachineReading machine;
        double cpuPercent;
        double? machineCpuPercent;
        lock (_lock)
        {
            _process.Refresh();
            machine = machineReader.Read();
            var sample = CpuSample.From(DateTime.UtcNow, _process.TotalProcessorTime, machine);
            (cpuPercent, machineCpuPercent) = ComputeCpuPercent(_lastCpu, sample, machine.ProcessorCount);
            _lastCpu = sample;
        }

        var gcInfo = GC.GetGCMemoryInfo();
        var usedMemoryMb = ToMb(_process.WorkingSet64 + machine.Children.Sum(child => child.MemoryBytes));
        var totalMemoryMb = ToMb(gcInfo.TotalAvailableMemoryBytes);
        if (totalMemoryMb <= 0)
            totalMemoryMb = Math.Max(usedMemoryMb, 1);

        var gcHeapMb = GC.GetTotalMemory(false) / (1024d * 1024d);

        if (networkMbps <= 0)
            networkMbps = GetActiveStreamNetworkMbps();

        var diskVolumes = diskMetricsProvider.GetVolumes();

        return new ServerMetricsSnapshotDto
        {
            Timestamp = DateTime.UtcNow,
            CpuPercent = cpuPercent,
            MemoryUsedMb = Math.Round(usedMemoryMb, 1),
            MemoryTotalMb = Math.Round(totalMemoryMb, 1),
            MachineCpuPercent = machineCpuPercent,
            MachineMemoryUsedMb = machine.Memory is { } used ? Math.Round(ToMb(used.Used), 1) : null,
            MachineMemoryTotalMb = machine.Memory is { } total ? Math.Round(ToMb(total.Total), 1) : null,
            MemoryLimitMb = machine.MemoryLimitBytes is { } limit && (machine.Memory is null || limit < machine.Memory.Value.Total)
                ? Math.Round(ToMb(limit), 1)
                : null,
            NetworkMbps = Math.Round(networkMbps, 2),
            GcHeapMb = Math.Round(gcHeapMb, 1),
            ThreadCount = _process.Threads.Count,
            UptimeSeconds = (long)(DateTime.UtcNow - _processStartUtc).TotalSeconds,
            OnlineUsersCount = hubPresenceTracker.GetOnlineUserCount(),
            ConnectedDevicesCount = hubPresenceTracker.GetConnectedDeviceCount(),
            DiskVolumes = diskVolumes
        };
    }

    private double GetActiveStreamNetworkMbps()
    {
        var totalKbps = activeStreamTracker.GetActiveStreams()
            .Select(s => s.StreamDecision?.Bitrate ?? 0)
            .Sum();

        return totalKbps / 1000d;
    }

    /// <summary>Share of the whole machine used by K7 and the programs it started, then by everything.</summary>
    internal static (double K7, double? Machine) ComputeCpuPercent(CpuSample? before, CpuSample now, int processorCount)
    {
        if (before is null)
            return (0, null);

        var elapsedMs = (now.At - before.At).TotalMilliseconds;
        if (elapsedMs <= 0)
            return (0, null);

        // A program that ended since is left out; one that started since counts whole.
        var usedMs = (now.Process - before.Process).TotalMilliseconds
            + now.Children.Sum(child => Math.Max(0, (child.Value - before.Children.GetValueOrDefault(child.Key)).TotalMilliseconds));
        var k7 = Math.Clamp(usedMs / (elapsedMs * Math.Max(1, processorCount)) * 100d, 0, 100);

        double? machine = null;
        if (before.Machine is { } first && now.Machine is { } last && last.Total > first.Total && last.Busy >= first.Busy)
            machine = Math.Clamp((last.Busy - first.Busy) * 100d / (last.Total - first.Total), k7, 100);

        return (Math.Round(k7, 1), machine is { } percent ? Math.Round(percent, 1) : null);
    }

    private static double ToMb(long bytes) => bytes / (1024d * 1024d);
}

internal sealed record CpuSample(DateTime At, TimeSpan Process, IReadOnlyDictionary<int, TimeSpan> Children, CpuTicks? Machine)
{
    public static CpuSample From(DateTime at, TimeSpan process, MachineReading machine) =>
        new(at, process, machine.Children.ToDictionary(child => child.Id, child => child.CpuTime), machine.Cpu);
}
