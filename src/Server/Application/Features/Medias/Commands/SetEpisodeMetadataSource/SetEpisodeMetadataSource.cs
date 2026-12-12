using Ardalis.GuardClauses;
using K7.Server.Application.Common;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Medias.Commands.QueueRefreshMediaMetadata;
using K7.Server.Application.Features.Medias.Queries.GetEpisodeMetadataSource;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Medias;

namespace K7.Server.Application.Features.Medias.Commands.SetEpisodeMetadataSource;

/// <summary>
/// Tells which episode of which provider an episode is, when the one of its own number is not
/// it: a special that TheTVDB and TMDb number apart, an episode cut in two. The series is read
/// again at once, and the choice holds through the next refreshes. Without a provider, the
/// episode goes back to the one of its own number at the provider that numbers the series.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record SetEpisodeMetadataSourceCommand(
    Guid EpisodeId,
    string? ProviderName,
    int? SeasonNumber,
    int? EpisodeNumber) : IRequest;

public class SetEpisodeMetadataSourceCommandHandler(IApplicationDbContext context, ISender sender)
    : IRequestHandler<SetEpisodeMetadataSourceCommand>
{
    public async Task Handle(SetEpisodeMetadataSourceCommand request, CancellationToken cancellationToken)
    {
        var episode = await context.Medias
            .OfType<SerieEpisode>()
            .Include(e => e.Serie).ThenInclude(s => s.ExternalIds)
            .FirstOrDefaultAsync(e => e.Id == request.EpisodeId, cancellationToken);
        Guard.Against.NotFound(request.EpisodeId, episode);

        if (string.IsNullOrWhiteSpace(request.ProviderName))
        {
            episode.ClearMetadataSource();
        }
        else
        {
            var providerName = MetadataProviderNames.Normalize(request.ProviderName.Trim().ToLowerInvariant());
            episode.UseMetadataSource(providerName, request.SeasonNumber!.Value, request.EpisodeNumber!.Value);
        }

        await context.SaveChangesAsync(cancellationToken);
        await sender.Send(new QueueRefreshMediaMetadataCommand { MediaId = episode.SerieId }, cancellationToken);
    }
}
