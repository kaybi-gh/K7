using System.Diagnostics;
using K7.Server.Application.Common.Configuration;
using K7.Shared.Dtos;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace K7.Server.Application.Services;

/// <summary>Counts the files K7 writes for itself. There can be many small ones, so the count runs aside and is kept.</summary>
public interface IK7FilesMeter
{
    K7FilesMeasure? Latest { get; }
    bool IsMeasuring { get; }

    /// <summary>Counts again when there is no recent count, or whenever <paramref name="force"/> is set.</summary>
    void Start(bool force = false);
}

public sealed record K7FilesMeasure(DateTime MeasuredAt, IReadOnlyList<K7FilesSize> Sizes);

public sealed record K7FilesSize(DiskUsageFileKind Kind, string Folder, long Bytes);

public sealed class K7FilesMeter(IOptions<PathsConfiguration> pathsOptions, ILogger<K7FilesMeter> logger) : IK7FilesMeter
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

    private static readonly EnumerationOptions Walk = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    private readonly PathsConfiguration _paths = pathsOptions.Value;
    private int _measuring;
    private volatile K7FilesMeasure? _latest;

    public K7FilesMeasure? Latest => _latest;

    public bool IsMeasuring => Volatile.Read(ref _measuring) == 1;

    public void Start(bool force = false)
    {
        if (!force && _latest is { } latest && DateTime.UtcNow - latest.MeasuredAt < MaxAge)
            return;

        if (Interlocked.Exchange(ref _measuring, 1) == 1)
            return;

        _ = Task.Run(Run);
    }

    internal static IReadOnlyList<K7FilesSize> Measure(PathsConfiguration paths)
    {
        var sizes = new Dictionary<DiskUsageFileKind, long>();
        Add(paths.Metadatas, KindOfMetadata);
        Add(paths.Transcoding, _ => DiskUsageFileKind.Transcoding);
        Add(paths.Logs, _ => DiskUsageFileKind.Logs);

        return sizes
            .Select(size => new K7FilesSize(size.Key, FolderOf(paths, size.Key), size.Value))
            .ToList();

        void Add(string folder, Func<string, DiskUsageFileKind> kindOf)
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
                return;

            foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", Walk))
            {
                try
                {
                    var kind = kindOf(Path.GetRelativePath(folder, file.FullName));
                    sizes[kind] = sizes.GetValueOrDefault(kind) + file.Length;
                }
                catch (IOException)
                {
                    // Deleted since it was listed.
                }
            }
        }
    }

    internal static DiskUsageFileKind KindOfMetadata(string relativePath) => Path.GetExtension(relativePath).ToLowerInvariant() switch
    {
        ".vtt" or ".srt" or ".ass" => DiskUsageFileKind.Subtitles,
        ".mp3" => DiskUsageFileKind.ThemeSongs,
        _ => relativePath.StartsWith("indexed-files", StringComparison.OrdinalIgnoreCase)
            ? DiskUsageFileKind.SeekbarThumbnails
            : DiskUsageFileKind.Pictures
    };

    private static string FolderOf(PathsConfiguration paths, DiskUsageFileKind kind) => kind switch
    {
        DiskUsageFileKind.Transcoding => paths.Transcoding,
        DiskUsageFileKind.Logs => paths.Logs,
        _ => paths.Metadatas
    };

    private void Run()
    {
        var elapsed = Stopwatch.StartNew();
        try
        {
            _latest = new K7FilesMeasure(DateTime.UtcNow, Measure(_paths));
            logger.LogDebug("Counted the files of K7 in {ElapsedMs} ms", elapsed.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to count the files of K7");
        }
        finally
        {
            Volatile.Write(ref _measuring, 0);
        }
    }
}
