using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Mappings;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;

namespace K7.Server.Application.Features.Diagnostics.Services;

/// <summary>The picture the diagnostics show beside a title or a person.</summary>
internal static class DiagnosticPictureReader
{
    private static readonly MetadataPictureType[] ShownTypes =
    [
        MetadataPictureType.Poster,
        MetadataPictureType.Cover,
        MetadataPictureType.Still,
        MetadataPictureType.Portrait
    ];

    /// <summary>
    /// By id. A track shows the cover of its album, a season without a poster the one of its series.
    /// </summary>
    public static async Task<Dictionary<Guid, MetadataPictureDto>> ReadAsync(
        IApplicationDbContext context,
        IReadOnlyCollection<Guid> mediaIds,
        IReadOnlyCollection<Guid> personIds,
        CancellationToken cancellationToken)
    {
        var parents = await context.Medias
            .OfType<MusicTrack>()
            .AsNoTracking()
            .Where(t => mediaIds.Contains(t.Id))
            .Select(t => new { t.Id, ParentId = t.AlbumId })
            .ToDictionaryAsync(t => t.Id, t => t.ParentId, cancellationToken);
        var seasons = await context.Medias
            .OfType<SerieSeason>()
            .AsNoTracking()
            .Where(s => mediaIds.Contains(s.Id))
            .Select(s => new { s.Id, s.SerieId })
            .ToListAsync(cancellationToken);
        foreach (var season in seasons)
            parents[season.Id] = season.SerieId;

        var owners = mediaIds.Concat(parents.Values).ToHashSet();
        var pictures = await context.MetadataPictures
            .AsNoTracking()
            .Include(p => p.Variants)
            .Where(p => ShownTypes.Contains(p.Type) && p.LocalPath != null)
            .Where(p => p.MediaId != null && owners.Contains(p.MediaId.Value)
                || p.PersonId != null && personIds.Contains(p.PersonId.Value))
            .ToListAsync(cancellationToken);

        var byOwner = pictures
            .GroupBy(p => p.MediaId ?? p.PersonId!.Value)
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(p => Array.IndexOf(ShownTypes, p.Type)).First().ToMetadataPictureDto());

        var result = new Dictionary<Guid, MetadataPictureDto>();
        foreach (var id in mediaIds.Concat(personIds))
        {
            if (byOwner.TryGetValue(id, out var picture)
                || parents.TryGetValue(id, out var parentId) && byOwner.TryGetValue(parentId, out picture))
            {
                result[id] = picture;
            }
        }

        return result;
    }
}
