using K7.Server.Application.Common;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Helpers;

namespace K7.Server.Application.Features.Medias.Commands.ReidentifyMedia;

public class ReidentifyMediaCommandValidator : AbstractValidator<ReidentifyMediaCommand>
{
    public ReidentifyMediaCommandValidator()
    {
        RuleFor(x => x.MediaId).NotEmpty();
        RuleFor(x => x.SelectedProvider).NotEmpty().MaximumLength(100);
        RuleFor(x => x.SelectedExternalId).NotEmpty().MaximumLength(500);
        // The id is kept under the provider chosen ("imdb" and "themoviedb" are kept as TMDb
        // ids): a TMDb id is a positive number.
        RuleFor(x => x.SelectedExternalId)
            .Must(MediaExternalIdRules.IsTmdbId)
            .When(x => MetadataProviderHostMapper.NormalizeProviderName(x.SelectedProvider) == MetadataProviderNames.Tmdb
                && !string.IsNullOrWhiteSpace(x.SelectedExternalId))
            .WithMessage(MediaExternalIdRules.TmdbIdNotNumberMessage);
    }
}
