using K7.Server.Application.Common;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Medias.Queries.GetEpisodeMetadataSource;
using K7.Server.Domain.Entities.Medias;

namespace K7.Server.Application.Features.Medias.Commands.SetEpisodeMetadataSource;

public class SetEpisodeMetadataSourceCommandValidator : AbstractValidator<SetEpisodeMetadataSourceCommand>
{
    public SetEpisodeMetadataSourceCommandValidator(IApplicationDbContext context)
    {
        When(c => !string.IsNullOrWhiteSpace(c.ProviderName), () =>
        {
            RuleFor(c => c.SeasonNumber).NotNull().GreaterThanOrEqualTo(0);
            RuleFor(c => c.EpisodeNumber).NotNull().GreaterThanOrEqualTo(0);

            // Read from a provider the series has no id for, the episode would get nothing.
            RuleFor(c => c)
                .MustAsync(async (command, cancellationToken) =>
                {
                    var episode = await context.Medias
                        .OfType<SerieEpisode>()
                        .AsNoTracking()
                        .Include(e => e.Serie).ThenInclude(s => s.ExternalIds)
                        .FirstOrDefaultAsync(e => e.Id == command.EpisodeId, cancellationToken);
                    if (episode is null)
                        return true;

                    var providerName = MetadataProviderNames.Normalize(command.ProviderName!.Trim().ToLowerInvariant());
                    return EpisodeMetadataSourceProviders.Of(episode.Serie).Contains(providerName);
                })
                .WithName(nameof(SetEpisodeMetadataSourceCommand.ProviderName))
                .WithMessage("The series has no id at this provider.");
        });
    }
}
