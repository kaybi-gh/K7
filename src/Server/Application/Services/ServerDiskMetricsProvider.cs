using K7.Server.Application.Common.Configuration;
using K7.Server.Application.Common.Interfaces;
using K7.Shared.Dtos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace K7.Server.Application.Services;

public interface IServerDiskMetricsProvider
{
    IReadOnlyList<ServerDiskVolumeDto> GetVolumes();

    /// <summary>The physical disks behind the folders of K7 and of its libraries.</summary>
    ServerDiskMap GetDisks();

    /// <summary>Reads the disks again at the next call.</summary>
    void Reset();
}

/// <param name="Name">Name given to the volume, null when it has none.</param>
/// <param name="Device">What tells the disk apart: a drive letter, a device or a network share.</param>
/// <param name="HoldsApplication">K7 itself runs from this disk.</param>
public sealed record ServerDisk(string? Name, string Device, long TotalBytes, long FreeBytes, bool HoldsApplication);

public sealed record ServerDiskMap(IReadOnlyList<ServerDisk> Disks, Func<string, ServerDisk?> Find);

public sealed class ServerDiskMetricsProvider(
    IOptions<PathsConfiguration> pathsOptions,
    IServiceScopeFactory scopeFactory,
    ILogger<ServerDiskMetricsProvider> logger) : IServerDiskMetricsProvider
{
    private const long SameDiskTolerance = 64L * 1024 * 1024;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);
    private readonly PathsConfiguration _paths = pathsOptions.Value;
    private readonly object _lock = new();
    private Snapshot? _cached;
    private DateTime _cachedAt = DateTime.MinValue;

    public IReadOnlyList<ServerDiskVolumeDto> GetVolumes() => GetSnapshot().Volumes;

    public ServerDiskMap GetDisks() => GetSnapshot().Map;

    public void Reset()
    {
        lock (_lock)
            _cached = null;
    }

    private Snapshot GetSnapshot()
    {
        lock (_lock)
        {
            if (_cached is not null && DateTime.UtcNow - _cachedAt < CacheDuration)
                return _cached;

            _cached = ComputeVolumes();
            _cachedAt = DateTime.UtcNow;
            return _cached;
        }
    }

    private Snapshot ComputeVolumes()
    {
        var monitoredPaths = GetMonitoredPaths();

        // On Linux, Path.GetPathRoot is always "/". Match the mount table so bind-mounted
        // library disks are reported separately, and collapse mounts that share a device.
        var mounts = OperatingSystem.IsWindows() ? [] : ReadMounts();
        var groups = GroupMonitoredPaths(monitoredPaths, path => MatchPath(path, mounts));
        var readings = new List<VolumeReading>(groups.Count);
        foreach (var group in groups)
        {
            try
            {
                var drive = new DriveInfo(group.Match.QueryPath);
                if (!drive.IsReady || drive.TotalSize <= 0)
                    continue;

                readings.Add(new VolumeReading(group, ReadVolumeLabel(drive), drive.TotalSize, drive.AvailableFreeSpace));
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Skipping disk volume at {Path}", group.Match.QueryPath);
            }
        }

        readings = MergeSameDisk(readings);
        var disks = readings.Select(ToDisk).ToList();
        var diskByKey = new Dictionary<string, ServerDisk>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < readings.Count; i++)
        {
            foreach (var key in readings[i].Group.Keys)
                diskByKey[key] = disks[i];
        }

        return new Snapshot(
            readings.Select(ToVolumeDto).ToList(),
            new ServerDiskMap(disks, path => MatchPath(ResolvePath(path), mounts) is { } match
                ? diskByKey.GetValueOrDefault(match.Key)
                : null));
    }

    /// <summary>
    /// One physical disk can be mounted under several device numbers: the layer a container runs on, Btrfs
    /// subvolumes, shares of one server. They report the same size and the same free space.
    /// </summary>
    internal static List<VolumeReading> MergeSameDisk(IReadOnlyList<VolumeReading> readings)
    {
        var merged = new List<VolumeReading>(readings.Count);
        foreach (var reading in readings)
        {
            var index = merged.FindIndex(other => IsSameDisk(other, reading));
            if (index < 0)
            {
                merged.Add(reading);
                continue;
            }

            // The real mount says more about the disk than the layer above it.
            var known = merged[index];
            var (kept, dropped) = IsLayer(known.Group.Match.FileSystem) ? (reading, known) : (known, reading);
            kept.Group.Libraries.AddRange(dropped.Group.Libraries);
            kept.Group.Keys.UnionWith(dropped.Group.Keys);
            kept.Group.IsRoot |= dropped.Group.IsRoot;
            merged[index] = kept;
        }

        return merged;
    }

    private static bool IsSameDisk(VolumeReading a, VolumeReading b) =>
        a.TotalBytes == b.TotalBytes
        && Math.Abs(a.FreeBytes - b.FreeBytes) <= SameDiskTolerance
        && (CanShareDisk(a.Group.Match.FileSystem) || CanShareDisk(b.Group.Match.FileSystem));

    private static bool IsLayer(string fileSystem) => fileSystem is "overlay" or "aufs";

    private static bool CanShareDisk(string fileSystem) =>
        IsLayer(fileSystem)
        || fileSystem is "btrfs" or "cifs" or "smb3" or "nfs" or "nfs4" or "9p" or "virtiofs" or "fakeowner"
        || fileSystem.StartsWith("fuse", StringComparison.Ordinal);

    private static ServerDisk ToDisk(VolumeReading reading)
    {
        var match = reading.Group.Match;
        return new ServerDisk(
            HasDistinctVolumeLabel(reading.Label, match.DisplayRoot) ? reading.Label : null,
            string.IsNullOrEmpty(match.Source) || IsLayer(match.FileSystem) ? match.DisplayRoot : match.Source,
            reading.TotalBytes,
            reading.FreeBytes,
            reading.Group.IsRoot);
    }

    private static string? ReadVolumeLabel(DriveInfo drive)
    {
        try
        {
            return drive.VolumeLabel;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private IReadOnlyList<UnixMountTable.Mount> ReadMounts()
    {
        try
        {
            var mounts = UnixMountTable.Read();
            if (mounts.Count == 0)
                logger.LogDebug("Mount table unavailable. Disk metrics fall back to each monitored path.");

            return mounts;
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Failed to read mount table for disk metrics");
            return [];
        }
    }

    private List<MonitoredPath> GetMonitoredPaths()
    {
        var paths = new List<MonitoredPath>
        {
            new("Application", ResolvePath(AppContext.BaseDirectory), IsLibrary: false)
        };

        AddConfiguredPath(paths, "Config", _paths.Config, isLibrary: false);
        AddConfiguredPath(paths, "Metadatas", _paths.Metadatas, isLibrary: false);
        AddConfiguredPath(paths, "Logs", _paths.Logs, isLibrary: false);
        AddConfiguredPath(paths, "Transcoding", _paths.Transcoding, isLibrary: false);

        try
        {
            using var scope = scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var libraries = db.Libraries.AsNoTracking()
                .Where(l => l.RootPath != null && l.RootPath != "")
                .Select(l => new { l.Title, l.RootPath })
                .ToList();

            foreach (var library in libraries)
                AddConfiguredPath(paths, library.Title, library.RootPath!, isLibrary: true);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to load library paths for disk metrics");
        }

        return paths;
    }

    private static void AddConfiguredPath(List<MonitoredPath> paths, string label, string path, bool isLibrary)
    {
        var resolved = ResolvePath(path);
        if (string.IsNullOrWhiteSpace(resolved))
            return;

        var existingIndex = paths.FindIndex(p =>
            string.Equals(p.ResolvedPath, resolved, StringComparison.OrdinalIgnoreCase));
        if (existingIndex >= 0)
        {
            if (isLibrary && !paths[existingIndex].IsLibrary && !string.IsNullOrWhiteSpace(label))
                paths[existingIndex] = paths[existingIndex] with { Label = label, IsLibrary = true };

            return;
        }

        paths.Add(new MonitoredPath(label, resolved, isLibrary));
    }

    private static string ResolvePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return path;

        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception)
        {
            return path;
        }
    }

    internal static IReadOnlyList<VolumeGroup> GroupMonitoredPaths(
        IReadOnlyList<MonitoredPath> paths,
        Func<string, VolumeMatch?> matchPath)
    {
        if (paths.Count == 0)
            return [];

        var rootMatch = matchPath(paths[0].ResolvedPath);
        var rootKey = rootMatch?.Key;
        var groups = new Dictionary<string, VolumeGroup>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in paths)
        {
            var match = matchPath(path.ResolvedPath);
            if (match is null)
                continue;

            if (!groups.TryGetValue(match.Value.Key, out var group))
            {
                group = new VolumeGroup(match.Value)
                {
                    IsRoot = rootKey is not null
                        && string.Equals(match.Value.Key, rootKey, StringComparison.OrdinalIgnoreCase)
                };
                groups[match.Value.Key] = group;
            }

            if (!path.IsLibrary || string.IsNullOrWhiteSpace(path.Label))
                continue;

            var alreadyListed = group.Libraries.Any(library =>
                string.Equals(library.Label, path.Label, StringComparison.OrdinalIgnoreCase)
                && string.Equals(library.DisplayRoot, match.Value.DisplayRoot, StringComparison.Ordinal));
            if (alreadyListed)
                continue;

            group.Libraries.Add(new LibraryMount(path.Label, match.Value.DisplayRoot));
        }

        var ordered = new List<VolumeGroup>(groups.Count);
        if (rootKey is not null && groups.TryGetValue(rootKey, out var rootGroup))
            ordered.Add(rootGroup);

        foreach (var group in groups.Values
            .Where(group => rootKey is null || !string.Equals(group.Match.Key, rootKey, StringComparison.OrdinalIgnoreCase))
            .OrderBy(group => group.Match.DisplayRoot, StringComparer.OrdinalIgnoreCase))
        {
            ordered.Add(group);
        }

        return ordered;
    }

    internal static VolumeMatch? MatchPath(string path, IReadOnlyList<UnixMountTable.Mount> mounts)
    {
        if (OperatingSystem.IsWindows())
            return MatchWindowsPath(path);

        return MatchUnixPath(path, mounts);
    }

    internal static VolumeMatch? MatchWindowsPath(string path)
    {
        var root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root))
            return null;

        var display = root.TrimEnd('\\', '/');
        if (display.Length == 0)
            display = root;

        return new VolumeMatch(display, root, display);
    }

    internal static VolumeMatch? MatchUnixPath(string path, IReadOnlyList<UnixMountTable.Mount> mounts)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        var mount = UnixMountTable.FindBest(mounts, path);
        if (mount is not null)
            return new VolumeMatch(mount.Value.DeviceId, mount.Value.MountPoint, mount.Value.MountPoint, mount.Value.Source, mount.Value.FileSystem);

        var root = Path.GetPathRoot(path);
        if (string.IsNullOrEmpty(root))
            return null;

        var normalized = UnixMountTable.NormalizeMountPoint(path);
        return new VolumeMatch(normalized, normalized, normalized);
    }

    private static ServerDiskVolumeDto ToVolumeDto(VolumeReading reading)
    {
        var totalGb = reading.TotalBytes / (1024d * 1024 * 1024);
        var freeGb = reading.FreeBytes / (1024d * 1024 * 1024);
        var usedGb = totalGb - freeGb;
        var freePercent = totalGb > 0 ? freeGb / totalGb * 100 : 0;

        return new ServerDiskVolumeDto
        {
            Label = BuildLabel(reading.Label, reading.Group),
            UsedGb = Math.Round(usedGb, 1),
            TotalGb = Math.Round(totalGb, 1),
            FreePercent = Math.Round(freePercent, 1)
        };
    }

    internal static string BuildLabel(string? volumeLabel, VolumeGroup group)
    {
        var libraries = group.Libraries;
        if (libraries.Count == 1)
            return $"{libraries[0].Label} ({libraries[0].DisplayRoot})";

        if (libraries.Count > 1)
        {
            var sameRoot = libraries
                .Select(library => library.DisplayRoot)
                .Distinct(StringComparer.Ordinal)
                .Count() == 1;
            if (sameRoot)
            {
                var names = string.Join(", ", libraries.Select(library => library.Label));
                return $"{names} ({libraries[0].DisplayRoot})";
            }

            return string.Join(", ", libraries.Select(library => $"{library.Label} ({library.DisplayRoot})"));
        }

        var root = string.IsNullOrEmpty(group.Match.DisplayRoot) ? "/" : group.Match.DisplayRoot;
        if (HasDistinctVolumeLabel(volumeLabel, root))
            return $"{volumeLabel} ({root})";

        if (group.IsRoot)
            return $"Runtime ({root})";

        return root;
    }

    private static bool HasDistinctVolumeLabel(string? volumeLabel, string root)
    {
        if (string.IsNullOrWhiteSpace(volumeLabel))
            return false;

        return !string.Equals(volumeLabel, root, StringComparison.Ordinal)
            && volumeLabel != "/";
    }

    private sealed record Snapshot(IReadOnlyList<ServerDiskVolumeDto> Volumes, ServerDiskMap Map);
}

internal sealed record VolumeReading(VolumeGroup Group, string? Label, long TotalBytes, long FreeBytes);

internal readonly record struct MonitoredPath(string Label, string ResolvedPath, bool IsLibrary);

internal readonly record struct VolumeMatch(
    string Key,
    string QueryPath,
    string DisplayRoot,
    string Source = "",
    string FileSystem = "");

internal readonly record struct LibraryMount(string Label, string DisplayRoot);

internal sealed class VolumeGroup(VolumeMatch match)
{
    public VolumeMatch Match { get; } = match;
    public HashSet<string> Keys { get; } = new(StringComparer.OrdinalIgnoreCase) { match.Key };
    public List<LibraryMount> Libraries { get; } = [];
    public bool IsRoot { get; set; }
}
