using FluentValidation;
using FluentValidation.Results;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Services;
using K7.Server.Domain.Common;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Events;
using K7.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Features.Medias.Commands.SetMediaWatchState;

[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record SetMediaWatchStateCommand(Guid MediaId, bool Watched, WatchStateScope Scope) : IRequest<SetMediaWatchStateResult>;

public record SetMediaWatchStateResult(IReadOnlyList<Guid> AffectedMediaIds);

public class SetMediaWatchStateCommandValidator : AbstractValidator<SetMediaWatchStateCommand>
{
    public SetMediaWatchStateCommandValidator()
    {
        RuleFor(x => x.MediaId).NotEmpty();
        RuleFor(x => x.Scope).IsInEnum();
    }
}

public class SetMediaWatchStateCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IMediaAccessGuard accessGuard,
    IPlaybackBookmarkService bookmarkService,
    IPlaybackProgressNotifier progressNotifier,
    IMediaQueryCacheInvalidator cacheInvalidator)
    : IRequestHandler<SetMediaWatchStateCommand, SetMediaWatchStateResult>
{
    public async Task<SetMediaWatchStateResult> Handle(SetMediaWatchStateCommand request, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            return new SetMediaWatchStateResult([]);

        await accessGuard.EnsureAccessAsync(request.MediaId, cancellationToken);

        var media = await context.Medias
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == request.MediaId, cancellationToken);

        Guard.Against.NotFound(request.MediaId, media);
        ValidateScope(media, request.Scope);

        var targetMediaIds = await ResolveTargetMediaIdsAsync(media, request.Scope, cancellationToken);
        if (targetMediaIds.Count == 0)
            return new SetMediaWatchStateResult([]);

        // A shared profile keeps its own watch state and bookmarks, which is what its pages read.
        var sharedProfileId = await currentUser.GetSharedProfileIdAsync(cancellationToken);
        Guid? bookmarkUserId = sharedProfileId is null ? userId : null;

        var timeNow = DateTime.UtcNow;
        var existingStates = sharedProfileId is { } profileId
            ? await LoadSharedProfileStatesAsync(profileId, targetMediaIds, cancellationToken)
            : await LoadUserStatesAsync(userId, targetMediaIds, cancellationToken);

        var notifications = new List<(Guid MediaId, double Progress, bool IsCompleted, MediaType MediaType)>();
        Guid? episodeToComplete = null;

        foreach (var mediaId in targetMediaIds)
        {
            if (!existingStates.TryGetValue(mediaId, out var state))
            {
                state = CreateState(userId, sharedProfileId, mediaId);
                existingStates[mediaId] = state;
            }

            var wasCompleted = state.IsCompleted;
            var notifyType = mediaId == request.MediaId ? media.Type : MediaType.SerieEpisode;

            if (request.Watched)
            {
                if (!wasCompleted)
                {
                    state.Mark(completed: true, timeNow);
                    await bookmarkService.RemoveItemBookmarkAsync(bookmarkUserId, sharedProfileId, mediaId, cancellationToken);
                    notifications.Add((mediaId, 100, true, notifyType));

                    if (request.Scope == WatchStateScope.Item
                        && mediaId == request.MediaId
                        && media.Type == MediaType.SerieEpisode)
                    {
                        episodeToComplete = mediaId;
                    }
                }
            }
            else
            {
                if (wasCompleted)
                {
                    state.Mark(completed: false, timeNow);
                    notifications.Add((mediaId, 0, false, notifyType));
                }

                await bookmarkService.RemoveItemBookmarkAsync(bookmarkUserId, sharedProfileId, mediaId, cancellationToken);
            }
        }

        // A series followed while watched may need its next season: told once the marks are saved.
        // The follow belongs to the user, so a shared profile's marks do not count.
        if (sharedProfileId is null
            && request.Watched
            && notifications.Count > 0
            && SerieOf(media) is { } watchedSerieId)
        {
            existingStates[notifications[0].MediaId].Entity.AddDomainEvent(new SerieEpisodesWatchedEvent(userId, watchedSerieId));
        }

        if (request.Watched && episodeToComplete is { } episodeId)
            await bookmarkService.OnEpisodeCompletedAsync(bookmarkUserId, sharedProfileId, episodeId, timeNow, cancellationToken);
        else if (request.Watched && request.Scope == WatchStateScope.Season)
        {
            var lastEpisodeId = await context.Medias
                .OfType<SerieEpisode>()
                .Where(e => e.SeasonId == request.MediaId)
                .OrderByDescending(e => e.EpisodeNumber)
                .Select(e => e.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (lastEpisodeId != default)
                await bookmarkService.OnEpisodeCompletedAsync(bookmarkUserId, sharedProfileId, lastEpisodeId, timeNow, cancellationToken);
        }
        else if (request.Watched && request.Scope == WatchStateScope.Serie)
        {
            var lastEpisodeId = await context.Medias
                .OfType<SerieEpisode>()
                .Where(e => e.SerieId == request.MediaId)
                .OrderByDescending(e => e.Season.SeasonNumber)
                .ThenByDescending(e => e.EpisodeNumber)
                .Select(e => e.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (lastEpisodeId != default)
                await bookmarkService.OnEpisodeCompletedAsync(bookmarkUserId, sharedProfileId, lastEpisodeId, timeNow, cancellationToken);
        }
        else if (!request.Watched && request.Scope is WatchStateScope.Serie or WatchStateScope.Season)
        {
            var serieId = request.Scope == WatchStateScope.Serie
                ? request.MediaId
                : await context.Medias
                    .OfType<SerieSeason>()
                    .Where(s => s.Id == request.MediaId)
                    .Select(s => s.SerieId)
                    .FirstOrDefaultAsync(cancellationToken);

            if (serieId != default && sharedProfileId is { } dismissProfileId)
                await bookmarkService.DismissForSharedProfileAsync(serieId, dismissProfileId, cancellationToken);
            else if (serieId != default)
                await bookmarkService.DismissAsync(serieId, userId, cancellationToken);
        }

        await context.SaveChangesAsync(cancellationToken);

        cacheInvalidator.InvalidateAll();

        var identityUserId = currentUser.IdentityId;
        if (!string.IsNullOrEmpty(identityUserId))
        {
            foreach (var (mediaId, progress, isCompleted, mediaType) in notifications)
            {
                await progressNotifier.NotifyProgressUpdatedAsync(
                    identityUserId,
                    mediaId,
                    progress,
                    isCompleted,
                    mediaType,
                    cancellationToken);
            }

            if (notifications.Count > 0
                && request.Scope is WatchStateScope.Serie or WatchStateScope.Season)
            {
                await progressNotifier.NotifyProgressUpdatedAsync(
                    identityUserId,
                    request.MediaId,
                    request.Watched ? 100 : 0,
                    request.Watched,
                    media.Type,
                    cancellationToken);
            }
        }

        return new SetMediaWatchStateResult(notifications.Select(n => n.MediaId).ToList());
    }

    private async Task<Dictionary<Guid, WatchStateRow>> LoadUserStatesAsync(
        Guid userId,
        List<Guid> mediaIds,
        CancellationToken cancellationToken)
    {
        var states = await context.UserMediaStates
            .Where(s => s.UserId == userId && mediaIds.Contains(s.MediaId))
            .ToListAsync(cancellationToken);

        return states.ToDictionary(s => s.MediaId, s => new WatchStateRow(s, null));
    }

    private async Task<Dictionary<Guid, WatchStateRow>> LoadSharedProfileStatesAsync(
        Guid sharedProfileId,
        List<Guid> mediaIds,
        CancellationToken cancellationToken)
    {
        var states = await context.SharedProfileMediaStates
            .Where(s => s.SharedProfileId == sharedProfileId && mediaIds.Contains(s.MediaId))
            .ToListAsync(cancellationToken);

        return states.ToDictionary(s => s.MediaId, s => new WatchStateRow(null, s));
    }

    private WatchStateRow CreateState(Guid userId, Guid? sharedProfileId, Guid mediaId)
    {
        if (sharedProfileId is { } profileId)
        {
            var shared = new SharedProfileMediaState
            {
                SharedProfileId = profileId,
                MediaId = mediaId,
                PlayCount = 0,
                IsCompleted = false
            };
            context.SharedProfileMediaStates.Add(shared);
            return new WatchStateRow(null, shared);
        }

        var state = new UserMediaState
        {
            UserId = userId,
            MediaId = mediaId,
            PlayCount = 0,
            IsCompleted = false
        };
        context.UserMediaStates.Add(state);
        return new WatchStateRow(state, null);
    }

    private sealed record WatchStateRow(UserMediaState? User, SharedProfileMediaState? Shared)
    {
        public BaseEntity Entity => (BaseEntity?)User ?? Shared!;

        public bool IsCompleted => User?.IsCompleted ?? Shared!.IsCompleted;

        public void Mark(bool completed, DateTime timeNow)
        {
            if (User is not null)
            {
                User.IsCompleted = completed;
                User.LastInteractedAt = timeNow;
                return;
            }

            Shared!.IsCompleted = completed;
            Shared.LastInteractedAt = timeNow;
        }
    }

    private static Guid? SerieOf(BaseMedia media) => media switch
    {
        SerieEpisode episode => episode.SerieId,
        SerieSeason season => season.SerieId,
        Serie serie => serie.Id,
        _ => null
    };

    private static void ValidateScope(BaseMedia media, WatchStateScope scope)
    {
        var valid = scope switch
        {
            WatchStateScope.Item => media is Movie or SerieEpisode,
            WatchStateScope.Season => media is SerieSeason,
            WatchStateScope.Serie => media is Serie,
            _ => false
        };

        if (!valid)
            throw new ValidationException([new ValidationFailure(nameof(SetMediaWatchStateCommand.Scope), "Scope does not match the media type.")]);
    }

    private async Task<List<Guid>> ResolveTargetMediaIdsAsync(
        BaseMedia media,
        WatchStateScope scope,
        CancellationToken cancellationToken)
    {
        return scope switch
        {
            WatchStateScope.Item => [media.Id],
            WatchStateScope.Season => await context.Medias
                .OfType<SerieEpisode>()
                .Where(e => e.SeasonId == media.Id)
                .Select(e => e.Id)
                .ToListAsync(cancellationToken),
            WatchStateScope.Serie => await context.Medias
                .OfType<SerieEpisode>()
                .Where(e => e.SerieId == media.Id)
                .Select(e => e.Id)
                .ToListAsync(cancellationToken),
            _ => []
        };
    }
}
