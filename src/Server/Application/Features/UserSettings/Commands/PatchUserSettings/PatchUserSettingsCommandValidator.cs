namespace K7.Server.Application.Features.UserSettings.Commands.PatchUserSettings;

public class PatchUserSettingsCommandValidator : AbstractValidator<PatchUserSettingsCommand>
{
    public PatchUserSettingsCommandValidator()
    {
        RuleFor(x => x.Section).NotEmpty();
        RuleFor(x => x.LibraryId).NotEqual(Guid.Empty).When(x => x.LibraryId.HasValue);
        RuleFor(x => x.Patch).NotNull();
        RuleFor(x => x.Patch)
            .Must(patch => !patch.IsEmpty)
            .When(x => x.Patch is not null)
            .WithMessage("The patch changes nothing.");
    }
}
