using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Commands.UpdateDefaultDiscoveryPreferences;

public class UpdateDefaultDiscoveryPreferencesCommandValidator : AbstractValidator<UpdateDefaultDiscoveryPreferencesCommand>
{
    public UpdateDefaultDiscoveryPreferencesCommandValidator()
    {
        RuleFor(x => x.Preferences).NotNull();
        RuleForEach(x => x.Preferences.MovieRows)
            .Must(row => row is not null && DiscoveryPreferencesRules.VideoKinds.Contains(row.Kind))
            .When(x => x.Preferences?.MovieRows is not null)
            .WithMessage("Unknown kind of movie row.");
        RuleForEach(x => x.Preferences.SerieRows)
            .Must(row => row is not null && DiscoveryPreferencesRules.VideoKinds.Contains(row.Kind))
            .When(x => x.Preferences?.SerieRows is not null)
            .WithMessage("Unknown kind of series row.");
        RuleForEach(x => x.Preferences.MusicRows)
            .Must(row => row is not null && DiscoveryRowKinds.IsMusic(row.Kind))
            .When(x => x.Preferences?.MusicRows is not null)
            .WithMessage("Unknown kind of music row.");
        RuleForEach(x => x.Preferences.Rows)
            .Must(row => row is not null && DiscoveryPreferencesRules.Kinds.Contains(row.Kind))
            .When(x => x.Preferences?.Rows is not null)
            .WithMessage("Unknown kind of row.");
    }
}
