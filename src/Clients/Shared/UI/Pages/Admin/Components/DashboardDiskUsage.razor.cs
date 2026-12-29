using System.Globalization;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Components;

/// <summary>What takes the room on each disk: the libraries, the files of K7, and what K7 does not know.</summary>
public partial class DashboardDiskUsage : IDisposable
{
    private const int TonesPerType = 3;

    private readonly CancellationTokenSource _cts = new();
    private readonly HashSet<string> _open = [];
    private DiskUsageDto? _usage;
    private List<DiskView> _disks = [];
    private bool _loading = true;
    private bool _checking;
    private DateTime? _seenTick;
    private (string Device, string Part)? _active;

    /// <summary>Time of the last figures of the server: while it counts its files, each new one asks for the result.</summary>
    [Parameter] public DateTime? Tick { get; set; }

    [Inject] private IServerInfoService ServerInfo { get; set; } = default!;

    private string? MeasuredText => _usage switch
    {
        null => null,
        { IsMeasuring: true } => L["DiskMeasuring"],
        { MeasuredAt: { } at } => string.Format(L["DiskMeasuredAt"], FormatTime(at.ToLocalTime())),
        _ => null
    };

    protected override Task OnInitializedAsync() => LoadAsync();

    protected override async Task OnParametersSetAsync()
    {
        if (Tick == _seenTick)
            return;

        _seenTick = Tick;
        if (_usage?.IsMeasuring != true || _checking)
            return;

        _checking = true;
        await LoadAsync();
        _checking = false;
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }

    private async Task LoadAsync()
    {
        try
        {
            if (await ServerInfo.GetDiskUsageAsync(_cts.Token) is { } usage)
            {
                _usage = usage;
                _disks = usage.Disks.Select(disk => BuildDisk(disk, usage)).ToList();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception)
        {
            // The rest of the dashboard stays useful without it.
        }

        _loading = false;
    }

    private async Task RefreshAsync()
    {
        try
        {
            await ServerInfo.RefreshDiskUsageAsync(_cts.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception)
        {
            // Read what the server has.
        }

        await LoadAsync();
    }

    private DiskView BuildDisk(DiskUsageDiskDto disk, DiskUsageDto usage)
    {
        var parts = new List<PartView>();
        var seen = new Dictionary<LibraryMediaType, int>();
        foreach (var library in disk.Libraries)
        {
            var rank = seen.GetValueOrDefault(library.MediaType);
            seen[library.MediaType] = rank + 1;
            parts.Add(new PartView(
                library.Id.ToString(),
                library.Title,
                string.Format(L[library.FileCount == 1 ? "DiskFileCountOne" : "DiskFileCount"], library.FileCount.ToString("N0")),
                library.SizeBytes,
                $"{library.MediaType.ToString().ToLowerInvariant()}-{Math.Min(rank, TonesPerType - 1)}",
                IconOf(library.MediaType),
                Href: $"/admin/libraries/{library.Id}"));
        }

        var k7Bytes = disk.K7Files.Sum(files => files.SizeBytes);
        var isPending = usage.MeasuredAt is null && usage.IsMeasuring;
        if (disk.K7Files.Count > 0 || (isPending && disk.HoldsApplication))
        {
            parts.Add(new PartView(
                "k7",
                L["DiskK7Files"],
                isPending ? L["DiskMeasuring"] : L["DiskK7FilesHint"],
                k7Bytes,
                "k7",
                Phosphor.HardDrives,
                Details: isPending ? [] : disk.K7Files,
                IsPending: isPending));
        }

        var used = Math.Max(0, disk.TotalBytes - disk.FreeBytes);
        parts.Add(new PartView(
            "other",
            L["DiskOtherFiles"],
            L["DiskOtherFilesHint"],
            Math.Max(0, used - k7Bytes - disk.Libraries.Sum(library => library.SizeBytes)),
            "other",
            Phosphor.File));

        return new DiskView(
            TitleOf(disk, usage.Disks.Count),
            disk.Device,
            used,
            disk.FreeBytes,
            disk.TotalBytes,
            DiskSpaceFormatter.LevelOf(disk.FreeBytes, disk.TotalBytes),
            parts);
    }

    private string TitleOf(DiskUsageDiskDto disk, int diskCount)
    {
        if (!string.IsNullOrWhiteSpace(disk.Name))
            return disk.Name;

        if (diskCount == 1)
            return L["DiskOfServer"];

        return disk.Libraries switch
        {
            [] => disk.HoldsApplication || disk.K7Files.Count > 0 ? L["DiskSystem"] : disk.Device,
            [var only] => only.Title,
            [var first, var second] => string.Format(L["DiskTitleTwo"], first.Title, second.Title),
            [var first, var second, _] => string.Format(L["DiskTitleThree"], first.Title, second.Title),
            [var first, var second, ..] => string.Format(L["DiskTitleMore"], first.Title, second.Title, disk.Libraries.Count - 2)
        };
    }

    private static string IconOf(LibraryMediaType type) => type switch
    {
        LibraryMediaType.Movie => Phosphor.FilmStrip,
        LibraryMediaType.Serie => Phosphor.Television,
        LibraryMediaType.Music => Phosphor.MusicNote,
        _ => Phosphor.Folder
    };

    private static string FormatTime(DateTime at) =>
        at.Date == DateTime.Today ? at.ToString("t", CultureInfo.CurrentCulture) : at.ToString("g", CultureInfo.CurrentCulture);

    private string Size(long bytes)
    {
        var amount = DiskSpaceFormatter.FromBytes(bytes);
        return $"{amount.Text} {L[amount.UnitKey]}";
    }

    private string Percent(long bytes, long total)
    {
        var percent = total > 0 ? bytes * 100d / total : 0;
        return percent is > 0 and < 1
            ? L["DiskUnderOnePercent"]
            : string.Format(L["Percent"], percent.ToString("0"));
    }

    private string BarLabel(DiskView disk) => string.Join(
        ", ",
        disk.Parts.Where(part => part.Bytes > 0).Select(part => $"{part.Title} {Size(part.Bytes)}")
            .Append($"{Size(disk.FreeBytes)} {L["DiskFree"]}"));

    private bool IsActive(DiskView disk, PartView part) => _active == (disk.Device, part.Key);

    private string RowClass(DiskView disk, PartView part) =>
        $"disk-usage__row focusable {(IsActive(disk, part) ? "disk-usage__row--active" : "")}".TrimEnd();

    private bool IsOpen(DiskView disk) => _open.Contains(disk.Device);

    private void Toggle(DiskView disk)
    {
        if (!_open.Remove(disk.Device))
            _open.Add(disk.Device);
    }

    private sealed record DiskView(
        string Title,
        string Device,
        long UsedBytes,
        long FreeBytes,
        long TotalBytes,
        DiskSpaceLevel Level,
        IReadOnlyList<PartView> Parts);

    private sealed record PartView(
        string Key,
        string Title,
        string Hint,
        long Bytes,
        string Tone,
        string Icon,
        string? Href = null,
        IReadOnlyList<DiskUsageFilesDto>? Details = null,
        bool IsPending = false)
    {
        public IReadOnlyList<DiskUsageFilesDto> Details { get; } = Details ?? [];
    }
}
