using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.QueryExtensions;
using K7.Server.Application.Features.Restrictions.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Common.Services;

public sealed record BackdropPick(Guid Id, string? DominantColor);

/// <summary>
/// Default backdrops for the cards of Explore: always one of a title the account
/// sees, so a restricted account is not shown the picture of a hidden title, and always one rated
/// for every audience: an unrated movie or series is left out, music has no rating.
/// </summary>
public sealed class BackdropPicker(IApplicationDbContext context, IUser currentUser, MediaAccessFilter mediaAccessFilter)
{
    /// <summary>The backdrop of the first suitable title by name, for each group: also one that has a picture
    /// of its own, for the preview of what it goes back to.</summary>
    public async Task<IReadOnlyDictionary<Guid, BackdropPick>> ForGroupsAsync(
        IEnumerable<LibraryGroup> groups,
        CancellationToken cancellationToken)
    {
        var picks = new Dictionary<Guid, BackdropPick>();
        var filled = groups.Where(group => group.Libraries.Count > 0).ToList();
        if (filled.Count == 0 || await VisibleAsync(cancellationToken) is not { } visible)
            return picks;

        foreach (var group in filled)
        {
            var titles = visible.WhereAvailableInLibraries(context, [.. group.Libraries.Select(library => library.Id)]);
            var pick = await Backdrops(titles)
                .OrderBy(picture => picture.Media!.Title)
                .ThenBy(picture => picture.Id)
                .Select(picture => new BackdropPick(picture.Id, picture.DominantColor))
                .FirstOrDefaultAsync(cancellationToken);
            if (pick is not null)
                picks[group.Id] = pick;
        }

        return picks;
    }

    /// <summary>The backdrop of the title added last.</summary>
    public async Task<BackdropPick?> LatestAsync(CancellationToken cancellationToken) =>
        await VisibleAsync(cancellationToken) is { } visible
            ? await Backdrops(visible)
                .OrderByDescending(picture => picture.Media!.Created)
                .ThenBy(picture => picture.Id)
                .Select(picture => new BackdropPick(picture.Id, picture.DominantColor))
                .FirstOrDefaultAsync(cancellationToken)
            : null;

    private async Task<IQueryable<BaseMedia>?> VisibleAsync(CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            return null;

        var visible = await mediaAccessFilter.ApplyAllAsync(
            context.Medias.AsNoTracking(), userId, currentUser.SharedProfileId, cancellationToken);

        // Someone born today sees only what suits everyone.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return AgeRestrictionEvaluator.Apply(visible, today, today);
    }

    private IQueryable<MetadataPicture> Backdrops(IQueryable<BaseMedia> titles) =>
        context.MetadataPictures
            .AsNoTracking()
            .Where(picture => picture.Type == MetadataPictureType.Backdrop
                && picture.LocalPath != null
                && titles.Any(title => title.Id == picture.MediaId));
}
