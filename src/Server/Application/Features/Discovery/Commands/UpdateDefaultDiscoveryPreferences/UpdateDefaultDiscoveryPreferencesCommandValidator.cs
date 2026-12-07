using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Commands.UpdateDefaultDiscoveryPreferences;

public class UpdateDefaultDiscoveryPreferencesCommandValidator : AbstractValidator<UpdateDefaultDiscoveryPreferencesCommand>
{
    public UpdateDefaultDiscoveryPreferencesCommandValidator()
    {
        RuleFor(x => x.Preferences).NotNull();
        RuleForEach(x => x.Preferences.Rows)
            .Must(row => row is not null && DiscoveryPreferencesRules.Kinds.Contains(row.Kind))
            .When(x => x.Preferences?.Rows is not null)
            .WithMessage("Unknown kind of row.");
    }
}
