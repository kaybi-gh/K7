using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Services;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.Admin.Queries.GetDiskUsage;

[Authorize(Roles = Roles.Administrator)]
public record GetDiskUsageQuery : IRequest<DiskUsageDto>;

public class GetDiskUsageQueryHandler(
    IApplicationDbContext context,
    IServerDiskMetricsProvider diskMetrics,
    IK7FilesMeter filesMeter,
    IDatabaseFileLocator databaseFile) : IRequestHandler<GetDiskUsageQuery, DiskUsageDto>
{
    public async Task<DiskUsageDto> Handle(GetDiskUsageQuery request, CancellationToken cancellationToken)
    {
        filesMeter.Start();

        var libraries = await context.Libraries
            .AsNoTracking()
            .Where(l => l.RootPath != null && l.RootPath != "" && l.RootPathAccessible != false)
            .Select(l => new { l.Id, l.Title, l.MediaType, l.RootPath })
            .ToListAsync(cancellationToken);

        var sizes = await context.IndexedFiles
            .AsNoTracking()
            .GroupBy(f => f.LibraryId)
            .Select(g => new { LibraryId = g.Key, Count = g.Count(), Bytes = g.Sum(f => f.Size) })
            .ToDictionaryAsync(g => g.LibraryId, cancellationToken);

        var map = diskMetrics.GetDisks();

        // A folder that is gone would be counted on the disk its path falls back to.
        var libraryDisks = libraries
            .Where(l => Directory.Exists(l.RootPath))
            .Select(l => (Disk: map.Find(l.RootPath!), Usage: new DiskUsageLibraryDto
            {
                Id = l.Id,
                Title = l.Title,
                MediaType = l.MediaType,
                FileCount = sizes.GetValueOrDefault(l.Id)?.Count ?? 0,
                SizeBytes = sizes.GetValueOrDefault(l.Id)?.Bytes ?? 0
            }))
            .ToList();

        var measure = filesMeter.Latest;
        var fileDisks = GetK7Files(measure)
            .Where(f => f.Bytes > 0)
            .Select(f => (Disk: map.Find(f.Folder), Usage: new DiskUsageFilesDto { Kind = f.Kind, SizeBytes = f.Bytes }))
            .ToList();

        return new DiskUsageDto
        {
            MeasuredAt = measure?.MeasuredAt,
            IsMeasuring = filesMeter.IsMeasuring,
            Disks = map.Disks
                .Select(disk => new DiskUsageDiskDto
                {
                    Name = disk.Name,
                    Device = disk.Device,
                    TotalBytes = disk.TotalBytes,
                    FreeBytes = disk.FreeBytes,
                    HoldsApplication = disk.HoldsApplication,
                    Libraries = libraryDisks.Where(l => l.Disk == disk).Select(l => l.Usage).OrderByDescending(l => l.SizeBytes).ToList(),
                    K7Files = fileDisks.Where(f => f.Disk == disk).Select(f => f.Usage).OrderByDescending(f => f.SizeBytes).ToList()
                })
                .ToList()
        };
    }

    private IEnumerable<K7FilesSize> GetK7Files(K7FilesMeasure? measure)
    {
        foreach (var size in measure?.Sizes ?? [])
            yield return size;

        if (databaseFile.GetPath() is not { } path)
            yield break;

        // Sqlite keeps the latest writes in files next to the database.
        var bytes = new[] { path, $"{path}-wal", $"{path}-shm" }
            .Select(file => new FileInfo(file))
            .Where(file => file.Exists)
            .Sum(file => file.Length);
        yield return new K7FilesSize(DiskUsageFileKind.Database, Path.GetDirectoryName(path)!, bytes);
    }
}
