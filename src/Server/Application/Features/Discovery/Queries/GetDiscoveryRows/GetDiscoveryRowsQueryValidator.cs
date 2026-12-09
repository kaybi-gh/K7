using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Discovery.Queries.GetDiscoveryRows;

public class GetDiscoveryRowsQueryValidator : AbstractValidator<GetDiscoveryRowsQuery>
{
    public GetDiscoveryRowsQueryValidator()
    {
        // Music has its own rows (GetMusicDiscoveryRowsQuery).
        RuleFor(x => x.MediaType)
            .Must(mediaType => mediaType is null or MediaType.Movie or MediaType.Serie)
            .WithMessage("The rows are for movies or for series.");
    }
}
