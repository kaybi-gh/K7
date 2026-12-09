using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;

public class CreateMediaRequestCommandValidator : AbstractValidator<CreateMediaRequestCommand>
{
    public CreateMediaRequestCommandValidator()
    {
        RuleFor(x => x.MediaType)
            .Must(t => t is MediaType.Movie or MediaType.Serie or MediaType.MusicAlbum or MediaType.MusicArtist);
        RuleFor(x => x.Options!.ReleaseKinds)
            .Must(kinds => kinds is null || kinds.Count <= MusicReleaseKinds.Requestable.Count)
            .When(x => x.Options is not null);
        RuleFor(x => x.Options!.Seasons)
            .Must(seasons => seasons is null || seasons.Count <= SerieSeasonRules.MaxSeasons)
            .WithMessage($"A request names {SerieSeasonRules.MaxSeasons} seasons at most.")
            .Must(seasons => seasons is null
                || seasons.All(season => season is >= SerieSeasonRules.MinSeason and <= SerieSeasonRules.MaxSeason))
            .WithMessage($"Seasons go from {SerieSeasonRules.MinSeason} to {SerieSeasonRules.MaxSeason}.")
            .When(x => x.Options is not null);
        RuleFor(x => x.Options)
            .Must(options => options is null
                || (options.Seasons.Count == 0 && !options.WholeSeries && !options.FollowUpcomingSeasons && !options.FollowWhileWatching))
            .WithMessage("Seasons and follows of seasons are asked for a series only.")
            .When(x => x.MediaType != MediaType.Serie);
        RuleFor(x => x.ExternalId).NotEmpty().MaximumLength(64);
    }
}
