using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTask;
using K7.Server.Application.Features.Libraries.Commands.IndexLibraryPaths;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.MediaRequests.Commands.NotifyMediaImported;

/// <summary>
/// A service finished importing files: the library that holds each path scans it now instead
/// of waiting for its next scan. Returns the number of scans queued. A path outside every
/// library queues nothing: the service and K7 must see the files under the same path.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record NotifyMediaImportedCommand(IReadOnlyList<string> Paths) : IRequest<int>;

public class NotifyMediaImportedCommandHandler(IApplicationDbContext context, ISender sender)
    : IRequestHandler<NotifyMediaImportedCommand, int>
{
    public const int MaxPaths = 200;

    public async Task<int> Handle(NotifyMediaImportedCommand request, CancellationToken cancellationToken)
    {
        var paths = (request.Paths ?? [])
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .Distinct(StringComparer.Ordinal)
            .Take(MaxPaths)
            .ToList();

        if (paths.Count == 0)
            return 0;

        var libraries = await context.Libraries
            .AsNoTracking()
            .Where(l => l.RootPath != null && l.PeerServerId == null)
            .Select(l => new { l.Id, RootPath = l.RootPath! })
            .ToListAsync(cancellationToken);

        var queued = 0;
        foreach (var library in libraries)
        {
            var libraryPaths = paths.Where(p => IsUnder(p, library.RootPath)).ToList();
            if (libraryPaths.Count == 0)
                continue;

            await sender.Send(new CreateBackgroundTaskCommand
            {
                Request = new IndexLibraryPathsCommand(library.Id, libraryPaths),
                TargetEntityId = library.Id,
                TargetEntityTypeName = nameof(Library),
                Lane = BackgroundTaskLane.LibraryScan,
                WorkClass = BackgroundTaskWorkClass.CriticalLink,
                TriggeredBy = BackgroundTaskTriggeredBy.System,
                MaxAttempts = 1,
                TimeoutSeconds = 3600
            }, cancellationToken);
            queued++;
        }

        return queued;
    }

    // "/media/movies2/x" is not under "/media/movies": the root must end at a separator.
    private static bool IsUnder(string path, string rootPath)
    {
        var root = rootPath.TrimEnd('/', '\\');
        if (root.Length == 0 || !path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            return false;

        return path.Length == root.Length || path[root.Length] is '/' or '\\';
    }
}
