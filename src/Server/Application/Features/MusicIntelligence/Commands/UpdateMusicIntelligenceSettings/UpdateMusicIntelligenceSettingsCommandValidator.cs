using K7.Shared.Dtos;

namespace K7.Server.Application.Features.MusicIntelligence.Commands.UpdateMusicIntelligenceSettings;

public class UpdateMusicIntelligenceSettingsCommandValidator : AbstractValidator<UpdateMusicIntelligenceSettingsCommand>
{
    public UpdateMusicIntelligenceSettingsCommandValidator()
    {
        RuleFor(x => x.Settings).NotNull();
        RuleFor(x => x.Settings.AutoAnalysisDelayMinutes)
            .InclusiveBetween(1, MusicIntelligenceSettingsDto.MaxAutoAnalysisDelayMinutes)
            .When(x => x.Settings is not null);
        RuleFor(x => x.Settings.FullAnalysisIntervalDays)
            .InclusiveBetween(0, MusicIntelligenceSettingsDto.MaxFullAnalysisIntervalDays)
            .When(x => x.Settings is not null);
    }
}
