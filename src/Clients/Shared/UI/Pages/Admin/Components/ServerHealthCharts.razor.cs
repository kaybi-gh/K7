using System.Globalization;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Components;

/// <summary>What the machine uses, and the part K7 takes in it. K7 alone when the server does not know the machine.</summary>
public partial class ServerHealthCharts
{
    [Parameter] public IReadOnlyList<ServerMetricsSnapshotDto> Snapshots { get; set; } = [];
    [Parameter] public bool Compact { get; set; }

    /// <summary>The first figures are on their way: the charts keep their room.</summary>
    [Parameter] public bool Loading { get; set; }

    private Series _cpu = Series.Empty;
    private Series _memory = Series.Empty;
    private Series _network = Series.Empty;
    private List<string> _times = [];
    private int _builtSnapshotCount = -1;
    private DateTime _builtSnapshotTimestamp;

    private ServerMetricsSnapshotDto? Latest => Snapshots.Count > 0 ? Snapshots[^1] : null;

    private string? CpuDetail => Latest switch
    {
        null => null,
        { MachineCpuPercent: null } => L["K7Only"],
        _ => string.Format(L["K7Part"], FormatPercent(Latest.CpuPercent))
    };

    private string? MemoryDetail
    {
        get
        {
            if (Latest is null)
                return null;

            var used = FormatMemory(Latest.MemoryUsedMb);
            if (Latest.MemoryLimitMb is { } limit)
                return string.Format(L["K7PartLimited"], used, FormatMemory(limit));

            return Latest.MachineMemoryTotalMb is null ? L["K7Only"] : string.Format(L["K7Part"], used);
        }
    }

    protected override void OnParametersSet()
    {
        if (Snapshots.Count == 0)
        {
            _cpu = _memory = _network = Series.Empty;
            _builtSnapshotCount = 0;
            return;
        }

        var latest = Snapshots[^1];
        if (Snapshots.Count == _builtSnapshotCount && latest.Timestamp == _builtSnapshotTimestamp)
            return;

        _builtSnapshotCount = Snapshots.Count;
        _builtSnapshotTimestamp = latest.Timestamp;
        RebuildCharts();
    }

    private void RebuildCharts()
    {
        // The first reading has nothing to compare with: its curve starts at the share of K7.
        _cpu = Snapshots.Any(s => s.MachineCpuPercent is not null)
            ? new Series(Collect(s => s.MachineCpuPercent ?? s.CpuPercent), Collect(s => s.CpuPercent))
            : new Series(Collect(s => s.CpuPercent), []);
        _memory = Snapshots.Any(s => s.MachineMemoryTotalMb is > 0)
            ? new Series(Collect(MemoryPercent), Collect(K7MemoryPercent))
            : new Series(Collect(MemoryPercent), []);
        _network = new Series(Collect(s => s.NetworkMbps), []);
        _times = Snapshots.Select(s => s.Timestamp.ToLocalTime().ToString("T", CultureInfo.CurrentCulture)).ToList();
    }

    private List<double> Collect(Func<ServerMetricsSnapshotDto, double> value) => Snapshots.Select(value).ToList();

    private string FormatMemory(double megabytes)
    {
        var amount = DiskSpaceFormatter.FromBytes((long)(megabytes * 1024 * 1024));
        return $"{amount.Text} {L[amount.UnitKey]}";
    }

    private static double MemoryPercent(ServerMetricsSnapshotDto snapshot) =>
        snapshot is { MachineMemoryTotalMb: > 0, MachineMemoryUsedMb: { } used }
            ? used / snapshot.MachineMemoryTotalMb.Value * 100
            : Percent(snapshot.MemoryUsedMb, snapshot.MemoryTotalMb);

    private static double K7MemoryPercent(ServerMetricsSnapshotDto snapshot) =>
        Percent(snapshot.MemoryUsedMb, snapshot.MachineMemoryTotalMb ?? snapshot.MemoryTotalMb);

    private static double Percent(double used, double total) => total > 0 ? used / total * 100 : 0;

    private string FormatPercent(double value) => string.Format(L["Percent"], value.ToString("0"));

    private static string FormatMbps(double value) => $"{value:0.##} Mbps";

    private sealed record Series(IReadOnlyList<double> Values, IReadOnlyList<double> Part)
    {
        public static readonly Series Empty = new([], []);

        public bool HasPart => Part.Count > 0;
    }
}
