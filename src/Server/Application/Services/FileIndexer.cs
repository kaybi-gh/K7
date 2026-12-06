using System.Collections.Concurrent;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Extensions;
using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTasksBatch;
using K7.Server.Application.Features.IndexedFiles.Commands.CreateFileMetadatas;
using K7.Server.Application.Features.Medias.Commands.CreateMedia;
using K7.Server.Application.Features.Medias.Services;
using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using K7.Server.Application.Helpers;
using K7.Server.Application.Models;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.Files;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using K7.Server.Domain.Interfaces;
using K7.Server.Domain.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Services;

public class FileIndexer : IFileIndexer
{
    private const int SaveBatchSize = 500;
    private const int ScanParallelism = 4;
    private const int ProgressReportInterval = 250;

    private readonly ILogger<FileIndexer> _logger;
    private readonly IApplicationDbContext _context;
    private readonly ISender _sender;
    private readonly IAudioTagReader _audioTagReader;
    private readonly ILibraryScanProgressReporter _progressReporter;
    private readonly ILibraryNotifier _libraryNotifier;
    private readonly IMediaLibraryAvailabilityService _mediaLibraryAvailabilityService;

    public FileIndexer(
        ILogger<FileIndexer> logger,
        IApplicationDbContext context,
        ISender sender,
        IAudioTagReader audioTagReader,
        ILibraryScanProgressReporter progressReporter,
        ILibraryNotifier libraryNotifier,
        IMediaLibraryAvailabilityService mediaLibraryAvailabilityService)
    {
        _logger = logger;
        _context = context;
        _sender = sender;
        _audioTagReader = audioTagReader;
        _progressReporter = progressReporter;
        _libraryNotifier = libraryNotifier;
        _mediaLibraryAvailabilityService = mediaLibraryAvailabilityService;
    }

    public Task<LibraryScanResult> IndexAsync(Library library, CancellationToken cancellationToken = default)
    {
        Guard.Against.NullOrEmpty(library.RootPath);
        return IndexInternalAsync(library, ct => FileInfoHelper.GetSupportedFilesRecursively(library.RootPath!, ct), cancellationToken);
    }

    public Task<LibraryScanResult> IndexPathsAsync(Library library, IReadOnlyList<string> paths, CancellationToken cancellationToken = default)
    {
        Guard.Against.NullOrEmpty(library.RootPath);

        var normalizedRoot = PathHelper.NormalizePath(library.RootPath!);
        var underRootPaths = paths
            .Select(path => PathHelper.NormalizePath(path, library.RootPath!))
            .Where(path => PathHelper.IsPathUnderRoot(path, normalizedRoot))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (underRootPaths.Count == 0)
        {
            throw new ArgumentException("No paths are within the library root.", nameof(paths));
        }

        var normalizedPaths = underRootPaths
            .Where(path => !FileInfoHelper.IsExcludedPath(path))
            .ToList();

        if (normalizedPaths.Count == 0)
        {
            _logger.LogInformation(
                "Skipping path indexing for library {LibraryId}: all paths are excluded NAS/system directories.",
                library.Id);

            return Task.FromResult(new LibraryScanResult(0, 0, 0, 0, 0, [], []));
        }

        return IndexInternalAsync(
            library,
            ct => FileInfoHelper.GetSupportedFilesForPaths(normalizedPaths, ct),
            cancellationToken,
            scopePaths: normalizedPaths);
    }

    private async Task<LibraryScanResult> IndexInternalAsync(
        Library library,
        Func<CancellationToken, (List<ScannedFileEntry> Files, List<(string Path, string Error)> InaccessiblePaths)> scanFiles,
        CancellationToken cancellationToken,
        IReadOnlyList<string>? scopePaths = null)
    {
        List<CreateBackgroundTasksBatchItem> backgroundTasks = [];

        try
        {
            _logger.LogInformation("Starting indexing files of library {LibraryId}.", library.Id);

            await _progressReporter.ReportProgressAsync(library.Id, 0, 0, "scanning", cancellationToken);

            var (scannedEntries, inaccessiblePaths) = scanFiles(cancellationToken);
            var skippedFilePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            _logger.LogInformation(
                "Scan finished for library {LibraryId}: {FileCount} media files, {InaccessibleCount} inaccessible paths.",
                library.Id, scannedEntries.Count, inaccessiblePaths.Count);

            await _progressReporter.ReportProgressAsync(library.Id, 0, scannedEntries.Count, "comparing", cancellationToken);

            var existingFiles = await LoadExistingFilesAsync(library.Id, scopePaths, cancellationToken);

            var diff = BuildDiff(
                library.Id,
                library.RootPath!,
                scannedEntries,
                existingFiles,
                skippedFilePaths,
                inaccessiblePaths,
                cancellationToken);

            // Trust the filesystem scan membership for removals. A full File.Exists sweep over the
            // whole catalog is a common hang point on SMB/NAS and duplicates work already done by scan.
            // The guard keeps files when the share looks unmounted or their folder could not be read.
            var removalDecision = LibraryScanRemovalGuard.Apply(
                diff.RemovedFiles,
                library.RootPath!,
                isFullScan: scopePaths is null,
                scannedEntries.Count,
                libraryRootAvailable: diff.RemovedFiles.Count == 0
                    || FileInfoHelper.IsDirectoryPopulated(library.RootPath!, cancellationToken),
                inaccessiblePaths);
            LogProtectedRemovals(library, removalDecision);

            var removedFiles = removalDecision.FilesToRemove;
            var removedIds = removedFiles.Select(f => f.Id).ToHashSet();

            var unchangedFiles = diff.UnchangedFiles.Where(f => !removedIds.Contains(f.Id)).ToList();
            var addedFiles = diff.AddedFiles;
            var renamedFiles = diff.RenamedFiles.Where(pair => !removedIds.Contains(pair.OldFile.Id)).ToList();

            var unchangedToReIdentify = unchangedFiles
                .Where(x => x.Identification is null || !x.MediaId.HasValue)
                .ToList();

            var modifiedAsNew = new List<IndexedFile>();
            var modifiedTotal = diff.ModifiedFiles.Count;
            for (var i = 0; i < diff.ModifiedFiles.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var pair = diff.ModifiedFiles[i];
                if (removedIds.Contains(pair.ExistingFile.Id))
                    continue;

                try
                {
                    modifiedAsNew.Add(ApplyContentChange(pair.ExistingFile, pair.ScannedFile, cancellationToken));
                }
                catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
                {
                    skippedFilePaths.Add(pair.ScannedFile.Path);
                    inaccessiblePaths.Add((pair.ScannedFile.Path, ex.Message));
                    _logger.LogWarning(ex, "Skipping modified file during hash: {Path}", pair.ScannedFile.Path);
                }

                if ((i + 1) % ProgressReportInterval == 0 || i + 1 == modifiedTotal)
                {
                    await _progressReporter.ReportProgressAsync(
                        library.Id, i + 1, Math.Max(modifiedTotal, 1), "comparing", cancellationToken);
                }
            }

            var toBeIdentifiedFiles = addedFiles
                .Concat(unchangedToReIdentify)
                .Concat(modifiedAsNew.Where(f => f.Identification is null || !f.MediaId.HasValue))
                .ToList();

            var unchangedCount = unchangedFiles.Count;
            var addedCount = addedFiles.Count;
            var removedCount = removedFiles.Count;
            var renamedCount = renamedFiles.Count;
            var modifiedCount = modifiedAsNew.Count;

            _logger.LogInformation(
                "Found {UnchangedCount} unchanged, {AddedCount} added, {ModifiedCount} modified, {RemovedCount} removed, {SkippedCount} skipped, {RenamedCount} renamed files. {ToIdentifyCount} files to be identified. {InaccessibleCount} inaccessible directories.",
                unchangedCount, addedCount, modifiedCount, removedCount, skippedFilePaths.Count, renamedCount, toBeIdentifiedFiles.Count, inaccessiblePaths.Count);

            foreach (var file in removedFiles)
            {
                _logger.LogInformation("Removing indexed file no longer present on disk: {Path}", file.Path);
            }

            foreach (var (path, error) in inaccessiblePaths)
            {
                _logger.LogWarning("Inaccessible directory {Path}: {Error}", path, error);
            }

            await ProcessRemovedFilesAsync(removedFiles, cancellationToken);

            // Both probe and media creation tasks are enqueued as their files get persisted, so the queue
            // starts working during the scan instead of after it. Identification still runs once over the
            // whole library so grouping stays correct, and a media creation task is only released once every
            // file it groups has been saved.
            var deferredProbeTasks = new List<CreateBackgroundTasksBatchItem>();
            var pendingMediaTasks = new List<PendingMediaTask>();

            // Files that are not new are already rows in the database, so they never gate a media task.
            var persistedFileIds = toBeIdentifiedFiles
                .Select(f => f.Id)
                .Except(addedFiles.Select(f => f.Id))
                .ToHashSet();

            IdentifyFiles(library, toBeIdentifiedFiles, pendingMediaTasks);
            ProcessAddedFiles(library, modifiedAsNew, deferredProbeTasks);
            await ProcessUnchangedFilesMissingMetadataAsync(library, unchangedFiles, deferredProbeTasks, cancellationToken);
            ProcessRenamedFiles(library, renamedFiles, backgroundTasks);

            foreach (var (existingFile, scannedFile) in diff.BackfillTimestampFiles)
                existingFile.LastWriteTimeUtc = scannedFile.LastWriteTimeUtc;

            // Existing rows are saved in SaveBatchSize chunks like the added ones: one transaction
            // for every re-identified, modified and backfilled row held the SQLite writer lock for
            // tens of seconds after an upgrade (players then hit "database is locked").
            var updatedFiles = unchangedToReIdentify
                .Concat(modifiedAsNew)
                .Concat(diff.BackfillTimestampFiles.Select(pair => pair.ExistingFile))
                .Distinct()
                .ToList();
            foreach (var batch in updatedFiles.Chunk(SaveBatchSize))
            {
                _context.IndexedFiles.UpdateRange(batch);
                await _context.SaveChangesAsync(cancellationToken);
                ClearChangeTracker();
            }

            foreach (var batch in addedFiles.Chunk(SaveBatchSize))
            {
                _context.IndexedFiles.AddRange(batch);
                await _context.SaveChangesAsync(cancellationToken);
                ClearChangeTracker();

                var batchProbeTasks = new List<CreateBackgroundTasksBatchItem>();
                ProcessAddedFiles(library, batch, batchProbeTasks);
                await EnqueueBackgroundTasksAsync(batchProbeTasks, cancellationToken);

                foreach (var file in batch)
                {
                    persistedFileIds.Add(file.Id);
                }

                await EnqueueReadyMediaTasksAsync(pendingMediaTasks, persistedFileIds, cancellationToken);
            }

            await _context.SaveChangesAsync(cancellationToken);
            ClearChangeTracker();

            await EnqueueBackgroundTasksAsync(deferredProbeTasks, cancellationToken);

            await SyncSidecarSubtitlesAsync(
                library,
                scannedEntries,
                unchangedFiles.Concat(renamedFiles.Select(pair => pair.OldFile)),
                cancellationToken);

            await _mediaLibraryAvailabilityService.RebuildForLibraryAsync(library.Id, cancellationToken);

            // Anything still pending references a file that was never part of a save batch; every row is
            // committed by now, so release the remainder unconditionally.
            await EnqueueBackgroundTasksAsync(
                pendingMediaTasks.Select(pending => pending.Item).ToList(),
                cancellationToken);
            pendingMediaTasks.Clear();

            // Renamed files produce their media tasks in ProcessRenamedFiles.
            await EnqueueBackgroundTasksAsync(backgroundTasks, cancellationToken);

            await _progressReporter.ReportProgressAsync(library.Id, scannedEntries.Count, scannedEntries.Count, "completed", cancellationToken);

            return new LibraryScanResult(
                unchangedCount,
                addedCount + modifiedCount,
                removedCount,
                renamedCount,
                skippedFilePaths.Count,
                [.. skippedFilePaths],
                inaccessiblePaths);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error indexing files in directory {RootPath}.", library.RootPath);
            throw;
        }
    }

    private async Task<List<IndexedFile>> LoadExistingFilesAsync(
        Guid libraryId,
        IReadOnlyList<string>? scopePaths,
        CancellationToken cancellationToken)
    {
        var query = _context.IndexedFiles
            .Where(f => f.LibraryId == libraryId)
            .AsNoTracking();

        if (scopePaths is { Count: > 0 })
        {
            IQueryable<IndexedFile>? scopedQuery = null;

            foreach (var scopePath in scopePaths.Select(PathHelper.NormalizePath))
            {
                var exactPath = scopePath;
                var forwardPrefix = scopePath.TrimEnd('/', '\\') + '/';
                var backPrefix = scopePath.TrimEnd('/', '\\') + '\\';
                var branch = query.Where(f =>
                    f.Path == exactPath
                    || f.Path.StartsWith(forwardPrefix)
                    || f.Path.StartsWith(backPrefix));

                scopedQuery = scopedQuery is null ? branch : scopedQuery.Union(branch);
            }

            return await scopedQuery!.ToListAsync(cancellationToken);
        }

        return await query.ToListAsync(cancellationToken);
    }

    private LibraryScanDiff BuildDiff(
        Guid libraryId,
        string libraryRootPath,
        IReadOnlyList<ScannedFileEntry> scannedEntries,
        IReadOnlyList<IndexedFile> existingFiles,
        HashSet<string> skippedFilePaths,
        List<(string Path, string Error)> inaccessiblePaths,
        CancellationToken cancellationToken)
    {
        var hashCache = new ConcurrentDictionary<string, uint>(StringComparer.OrdinalIgnoreCase);

        uint? TryComputeHash(ScannedFileEntry entry)
        {
            try
            {
                return hashCache.GetOrAdd(entry.Path, _ =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return new FileInfo(entry.Path).ComputeFileHash(cancellationToken);
                });
            }
            catch (Exception ex) when (ex is TimeoutException or IOException or UnauthorizedAccessException)
            {
                skippedFilePaths.Add(entry.Path);
                inaccessiblePaths.Add((entry.Path, ex.Message));
                _logger.LogWarning(ex, "Skipping file during hash: {Path}", entry.Path);
                return null;
            }
        }

        return LibraryScanDiffBuilder.Build(
            scannedEntries,
            existingFiles,
            skippedFilePaths,
            entry =>
            {
                var hash = TryComputeHash(entry);
                return hash is null ? null : entry.ToIndexedFile(libraryId, hash.Value);
            },
            libraryRootPath);
    }

    private static IndexedFile ApplyContentChange(
        IndexedFile existingFile,
        ScannedFileEntry scannedFile,
        CancellationToken cancellationToken)
    {
        var fileInfo = new FileInfo(scannedFile.Path);
        existingFile.Hash = fileInfo.ComputeFileHash(cancellationToken);
        existingFile.Size = scannedFile.Size;
        existingFile.LastWriteTimeUtc = scannedFile.LastWriteTimeUtc;
        existingFile.Name = scannedFile.Name;
        existingFile.Extension = scannedFile.Extension;
        existingFile.ParentDirectory = scannedFile.ParentDirectory;
        return existingFile;
    }

    private void IdentifyFiles(Library library, List<IndexedFile> toBeIdentifiedFiles, List<PendingMediaTask> pendingMediaTasks)
    {
        if (toBeIdentifiedFiles.Count == 0) return;

        switch (library.MediaType)
        {
            case LibraryMediaType.Movie:
                foreach (var file in toBeIdentifiedFiles)
                {
                    if (file.TryIdentifyMovie(out MediaIdentification? movieIdentification))
                    {
                        file.Identification = movieIdentification;
                        pendingMediaTasks.Add(new PendingMediaTask(new CreateBackgroundTasksBatchItem()
                        {
                            Request = new CreateMediaCommand()
                            {
                                IndexedFileIds = [file.Id],
                                MediaType = MediaType.Movie,
                                LibraryId = library.Id
                            },
                            TargetEntityId = file.Id,
                            TargetEntityTypeName = nameof(BaseMedia),
                            Lane = BackgroundTaskLane.Metadata,
                            MetadataProviderName = MetadataProviderHostMapper.NormalizeProviderName(library.MetadataProviderName),
                            WorkClass = BackgroundTaskWorkClass.CriticalLink,
                            TriggeredBy = BackgroundTaskTriggeredBy.System,
                            MaxAttempts = 5
                        }, [file.Id]));
                    }
                }
                break;

            case LibraryMediaType.Music:
                // Tags and path are read side by side, then the folder decides: one album per folder
                // (disc subfolders folded in), with album name and artist voted across its files.
                var evidences = new ConcurrentBag<MusicFileEvidence>();
                Parallel.ForEach(toBeIdentifiedFiles,
                    new ParallelOptions { MaxDegreeOfParallelism = ScanParallelism },
                    file =>
                    {
                        var evidence = BuildMusicFileEvidence(library, file);
                        if (evidence is not null)
                            evidences.Add(evidence);
                    });

                var filesById = toBeIdentifiedFiles
                    .DistinctBy(f => f.Id)
                    .ToDictionary(f => f.Id);

                foreach (var albumGroup in MusicAlbumGrouper.Group(evidences))
                {
                    var albumFiles = new List<IndexedFile>(albumGroup.Files.Count);
                    foreach (var evidence in albumGroup.Files)
                    {
                        var file = filesById[evidence.FileId];
                        file.Identification = evidence.ToIdentification(albumGroup.Evidence, file.Name);
                        albumFiles.Add(file);
                    }

                    var albumFilesIds = albumFiles.Select(f => f.Id).ToList();
                    pendingMediaTasks.Add(new PendingMediaTask(new CreateBackgroundTasksBatchItem()
                    {
                        Request = new CreateMediaCommand()
                        {
                            IndexedFileIds = albumFilesIds,
                            MediaType = MediaType.MusicAlbum,
                            LibraryId = library.Id
                        },
                        TargetEntityId = albumFiles[0].Id,
                        TargetEntityTypeName = nameof(BaseMedia),
                        Lane = BackgroundTaskLane.Metadata,
                        MetadataProviderName = MetadataProviderHostMapper.NormalizeProviderName(library.MetadataProviderName),
                        WorkClass = BackgroundTaskWorkClass.CriticalLink,
                        TriggeredBy = BackgroundTaskTriggeredBy.System,
                        MaxAttempts = 5
                    }, albumFilesIds));
                }
                break;

            case LibraryMediaType.Serie:
                foreach (var group in toBeIdentifiedFiles.GroupBy(
                             f => PathHelper.GetContainingDirectoryPath(f.Path),
                             StringComparer.OrdinalIgnoreCase))
                {
                    var filesInSameDirectory = group.ToList();
                    foreach (var file in filesInSameDirectory)
                        file.TryIdentifySerieEpisode(library, filesInSameDirectory);

                    SerieIdentificationConsensus.ApplyDirectoryTitleConsensus(filesInSameDirectory);
                }

                foreach (var serieGroup in toBeIdentifiedFiles
                    .Where(f => f.Identification?.SeriesTitle is not null)
                    .GroupBy(
                        f => MediaIdentityKeys.NormalizeSerieTitle(
                            f.Identification!.SeriesTitle!,
                            f.Identification.ReleaseYear?.Year),
                        StringComparer.OrdinalIgnoreCase))
                {
                    var serieFiles = serieGroup.ToList();
                    var serieFilesIds = serieFiles.Select(f => f.Id).ToList();
                    pendingMediaTasks.Add(new PendingMediaTask(new CreateBackgroundTasksBatchItem()
                    {
                        Request = new CreateMediaCommand()
                        {
                            IndexedFileIds = serieFilesIds,
                            MediaType = MediaType.Serie,
                            LibraryId = library.Id
                        },
                        TargetEntityId = serieFiles[0].Id,
                        TargetEntityTypeName = nameof(BaseMedia),
                        Lane = BackgroundTaskLane.Metadata,
                        MetadataProviderName = MetadataProviderHostMapper.NormalizeProviderName(library.MetadataProviderName),
                        WorkClass = BackgroundTaskWorkClass.CriticalLink,
                        TriggeredBy = BackgroundTaskTriggeredBy.System,
                        MaxAttempts = 5
                    }, serieFilesIds));
                }
                break;
        }
    }

    private static void ProcessAddedFiles(Library library, IEnumerable<IndexedFile> addedFiles, List<CreateBackgroundTasksBatchItem> backgroundTasks)
    {
        var fileType = library.MediaType switch
        {
            LibraryMediaType.Movie => FileType.Video,
            LibraryMediaType.Music => FileType.Audio,
            LibraryMediaType.Serie => FileType.Video,
            _ => throw new InvalidOperationException(),
        };

        foreach (var file in addedFiles)
        {
            backgroundTasks.Add(new CreateBackgroundTasksBatchItem()
            {
                Request = new CreateFileMetadatasCommand()
                {
                    Id = file.Id,
                    FileType = fileType
                },
                TargetEntityId = file.Id,
                TargetEntityTypeName = nameof(IndexedFile),
                Lane = BackgroundTaskLane.Probe,
                WorkClass = BackgroundTaskWorkClass.CriticalProbe,
                TriggeredBy = BackgroundTaskTriggeredBy.System,
                MaxAttempts = 5
            });
        }
    }

    /// <summary>
    /// A media creation task plus the files it needs persisted before it can run.
    /// </summary>
    private sealed record PendingMediaTask(CreateBackgroundTasksBatchItem Item, IReadOnlyList<Guid> RequiredFileIds);

    /// <summary>
    /// Enqueues every media creation task whose files are all persisted, and drops it from the pending set.
    /// </summary>
    /// <remarks>
    /// Identification runs once over the whole library so grouping stays correct (an album or a serie spans
    /// several save batches, and must yield a single task). Releasing a task only once its last file is
    /// saved gives progressive enqueue without ever producing two tasks for the same group.
    /// </remarks>
    private async Task EnqueueReadyMediaTasksAsync(
        List<PendingMediaTask> pendingMediaTasks,
        HashSet<Guid> persistedFileIds,
        CancellationToken cancellationToken)
    {
        if (pendingMediaTasks.Count == 0)
            return;

        var ready = new List<CreateBackgroundTasksBatchItem>();
        for (var i = pendingMediaTasks.Count - 1; i >= 0; i--)
        {
            var pending = pendingMediaTasks[i];
            if (!pending.RequiredFileIds.All(persistedFileIds.Contains))
                continue;

            ready.Add(pending.Item);
            pendingMediaTasks.RemoveAt(i);
        }

        await EnqueueBackgroundTasksAsync(ready, cancellationToken);
    }

    private async Task EnqueueBackgroundTasksAsync(List<CreateBackgroundTasksBatchItem> backgroundTasks, CancellationToken cancellationToken)
    {
        if (backgroundTasks.Count == 0)
            return;

        await _sender.Send(new CreateBackgroundTasksBatchCommand(backgroundTasks), cancellationToken);
    }

    private async Task ProcessUnchangedFilesMissingMetadataAsync(Library library, IEnumerable<IndexedFile> unchangedFiles, List<CreateBackgroundTasksBatchItem> backgroundTasks, CancellationToken cancellationToken)
    {
        var unchangedIds = unchangedFiles.Select(f => f.Id).ToList();
        if (unchangedIds.Count == 0) return;

        var idsWithMetadata = (await _context.FileMetadatas
            .Where(fm => unchangedIds.Contains(fm.IndexedFileId))
            .Select(fm => fm.IndexedFileId)
            .ToListAsync(cancellationToken))
            .ToHashSet();

        // Trust the scan: unchanged files were seen on disk during enumeration.
        var filesMissingMetadata = unchangedFiles
            .Where(f => !idsWithMetadata.Contains(f.Id))
            .ToList();
        if (filesMissingMetadata.Count == 0) return;

        _logger.LogInformation("Found {Count} unchanged files missing FileMetadata, creating tasks.", filesMissingMetadata.Count);

        ProcessAddedFiles(library, filesMissingMetadata, backgroundTasks);
    }

    /// <summary>
    /// Added and modified videos get their sidecar subtitle tracks from their probe. The others
    /// are not probed again, so their tracks are compared with what the scan found on disk.
    /// </summary>
    private async Task SyncSidecarSubtitlesAsync(
        Library library,
        IReadOnlyList<ScannedFileEntry> scannedEntries,
        IEnumerable<IndexedFile> knownFiles,
        CancellationToken cancellationToken)
    {
        if (library.MediaType is not (LibraryMediaType.Movie or LibraryMediaType.Serie))
            return;

        var scannedByPath = scannedEntries
            .GroupBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        // A file the scan did not list is skipped rather than seen as having lost its subtitles.
        var mediaIdsByFileId = new Dictionary<Guid, Guid?>();
        var videos = new List<(Guid IndexedFileId, string Path, IReadOnlyList<string> SidecarPaths)>();
        foreach (var file in knownFiles)
        {
            if (!scannedByPath.TryGetValue(file.Path, out var entry) || !mediaIdsByFileId.TryAdd(file.Id, file.MediaId))
                continue;

            videos.Add((file.Id, file.Path, entry.SidecarSubtitlePaths));
        }

        var changedFileIds = await SidecarSubtitleTrackSync.SyncAsync(_context, library.Id, videos, cancellationToken);
        ClearChangeTracker();
        if (changedFileIds.Count == 0)
            return;

        _logger.LogInformation(
            "Updated the sidecar subtitle tracks of {Count} files in library {LibraryId}.",
            changedFileIds.Count, library.Id);

        foreach (var mediaId in changedFileIds.Select(id => mediaIdsByFileId[id]).OfType<Guid>().Distinct())
            await _libraryNotifier.NotifyMediaIndexedFilesUpdatedAsync(mediaId, library.Id, cancellationToken);
    }

    private void LogProtectedRemovals(Library library, LibraryScanRemovalDecision decision)
    {
        if (decision.ProtectedFiles.Count == 0)
            return;

        switch (decision.BlockReason)
        {
            case LibraryScanRemovalBlockReason.LibraryRootUnavailable:
                _logger.LogWarning(
                    "Library {LibraryId} root {RootPath} is missing or empty: keeping {Count} indexed files the scan did not find. Check that the share is mounted.",
                    library.Id, library.RootPath, decision.ProtectedFiles.Count);
                break;
            case LibraryScanRemovalBlockReason.NoFilesFound:
                _logger.LogWarning(
                    "Scan of library {LibraryId} found no media files: keeping {Count} indexed files. Delete the library if its content is really gone.",
                    library.Id, decision.ProtectedFiles.Count);
                break;
            default:
                _logger.LogWarning(
                    "Keeping {Count} indexed files of library {LibraryId} located under folders that could not be read.",
                    decision.ProtectedFiles.Count, library.Id);
                break;
        }
    }

    private async Task ProcessRemovedFilesAsync(IReadOnlyList<IndexedFile> removedFiles, CancellationToken cancellationToken)
    {
        if (removedFiles.Count == 0)
            return;

        _logger.LogInformation("Removing {Count} indexed files no longer present on disk.", removedFiles.Count);

        var notifications = new HashSet<(Guid MediaId, Guid LibraryId)>();

        foreach (var batchIds in removedFiles.Select(f => f.Id).Chunk(SaveBatchSize))
        {
            var batch = await _context.IndexedFiles
                .Include(x => x.FileMetadata)
                .Where(x => batchIds.Contains(x.Id))
                .ToListAsync(cancellationToken);

            foreach (var entity in batch)
            {
                var formerMediaId = entity.MediaId;
                entity.MediaId = null;

                if (entity.FileMetadata is VideoFileMetadata videoMetadata)
                {
                    if (videoMetadata.Thumbnails is not null)
                    {
                        _context.MetadataPictures.Remove(videoMetadata.Thumbnails);
                        videoMetadata.Thumbnails = null;
                    }

                    _context.FileMetadatas.Remove(entity.FileMetadata);
                    entity.FileMetadata = null;
                }
                else if (entity.FileMetadata is not null)
                {
                    _context.FileMetadatas.Remove(entity.FileMetadata);
                    entity.FileMetadata = null;
                }

                _context.IndexedFiles.Remove(entity);
                entity.AddDomainEvent(new IndexedFileDeletedEvent(entity, formerMediaId, entity.LibraryId));

                if (formerMediaId is Guid mediaId)
                    notifications.Add((mediaId, entity.LibraryId));
            }

            await _context.SaveChangesAsync(cancellationToken);
            ClearChangeTracker();
        }

        foreach (var (mediaId, libraryId) in notifications)
        {
            await _libraryNotifier.NotifyMediaIndexedFilesUpdatedAsync(mediaId, libraryId, cancellationToken);
        }
    }

    private void ProcessRenamedFiles(Library library, IEnumerable<(IndexedFile NewFile, IndexedFile OldFile)> renamedFiles, List<CreateBackgroundTasksBatchItem> backgroundTasks)
    {
        foreach (var (newFile, oldFile) in renamedFiles)
        {
            oldFile.Extension = newFile.Extension;
            oldFile.Hash = newFile.Hash;
            oldFile.Name = newFile.Name;
            oldFile.ParentDirectory = newFile.ParentDirectory;
            oldFile.Path = newFile.Path;
            oldFile.Size = newFile.Size;
            oldFile.LastWriteTimeUtc = newFile.LastWriteTimeUtc;

            if (library.MediaType == LibraryMediaType.Movie
                && newFile.TryIdentifyMovie(out MediaIdentification? movieIdentification)
                && movieIdentification != oldFile.Identification)
            {
                oldFile.Identification = movieIdentification;
                backgroundTasks.Add(new CreateBackgroundTasksBatchItem()
                {
                    Request = new CreateMediaCommand()
                    {
                        IndexedFileIds = [oldFile.Id],
                        MediaType = MediaType.Movie,
                        LibraryId = library.Id
                    },
                    TargetEntityId = oldFile.Id,
                    TargetEntityTypeName = nameof(BaseMedia),
                    Lane = BackgroundTaskLane.Metadata,
                    MetadataProviderName = MetadataProviderHostMapper.NormalizeProviderName(library.MetadataProviderName),
                    WorkClass = BackgroundTaskWorkClass.CriticalLink,
                    TriggeredBy = BackgroundTaskTriggeredBy.System,
                    MaxAttempts = 5
                });
            }
            else if (library.MediaType == LibraryMediaType.Serie)
            {
                var previousIdentification = oldFile.Identification;
                if (oldFile.TryIdentifySerieEpisode(library, [oldFile]))
                {
                    if (!SerieIdentificationConsensus.EpisodeIdentityEquals(
                            previousIdentification,
                            oldFile.Identification))
                    {
                        backgroundTasks.Add(new CreateBackgroundTasksBatchItem()
                        {
                            Request = new CreateMediaCommand()
                            {
                                IndexedFileIds = [oldFile.Id],
                                MediaType = MediaType.Serie,
                                LibraryId = library.Id
                            },
                            TargetEntityId = oldFile.Id,
                            TargetEntityTypeName = nameof(BaseMedia),
                            Lane = BackgroundTaskLane.Metadata,
                            MetadataProviderName = MetadataProviderHostMapper.NormalizeProviderName(library.MetadataProviderName),
                            WorkClass = BackgroundTaskWorkClass.CriticalLink,
                            TriggeredBy = BackgroundTaskTriggeredBy.System,
                            MaxAttempts = 5
                        });
                    }
                }
                else
                {
                    oldFile.Identification = previousIdentification;
                }
            }

            _context.IndexedFiles.Update(oldFile);
        }
    }

    private MusicFileEvidence? BuildMusicFileEvidence(Library library, IndexedFile file)
    {
        var pathIdentification = file.ParseMusicTrackPath(library);
        if (pathIdentification is null)
            return null;

        AudioTagData? tags = null;
        try
        {
            tags = _audioTagReader.ReadTags(file.Path, includeCoverArt: false);
        }
        catch
        {
            // Tag reading failure is non-fatal - path-based evidence remains
        }

        return MusicFileEvidence.Create(
            file.Id,
            file.Path,
            file.Name,
            file.ParentDirectory,
            library.RootPath,
            pathIdentification,
            tags);
    }

    private void ClearChangeTracker()
    {
        if (_context is DbContext dbContext)
            dbContext.ChangeTracker.Clear();
    }
}
