namespace K7.Shared.Dtos;

public sealed record ServerMetricsSnapshotDto
{
    public required DateTime Timestamp { get; init; }

    /// <summary>K7 and the programs it started, such as FFmpeg.</summary>
    public required double CpuPercent { get; init; }

    /// <summary>K7 and the programs it started, such as FFmpeg.</summary>
    public required double MemoryUsedMb { get; init; }
    public required double MemoryTotalMb { get; init; }

    /// <summary>The whole machine. Null when the system does not give it, or from an older server.</summary>
    public double? MachineCpuPercent { get; init; }

    public double? MachineMemoryUsedMb { get; init; }
    public double? MachineMemoryTotalMb { get; init; }

    /// <summary>Memory the container may use, when it is less than the machine has.</summary>
    public double? MemoryLimitMb { get; init; }

    /// <summary>Sum of the bitrates of the current streams.</summary>
    public required double NetworkMbps { get; init; }
    public double GcHeapMb { get; init; }
    public int ThreadCount { get; init; }
    public long UptimeSeconds { get; init; }
    public int OnlineUsersCount { get; init; }
    public int ConnectedDevicesCount { get; init; }
    public IReadOnlyList<ServerDiskVolumeDto> DiskVolumes { get; init; } = [];
}

public sealed record ServerMetricsHistoryDto
{
    public required IReadOnlyList<ServerMetricsSnapshotDto> Snapshots { get; init; }
}
