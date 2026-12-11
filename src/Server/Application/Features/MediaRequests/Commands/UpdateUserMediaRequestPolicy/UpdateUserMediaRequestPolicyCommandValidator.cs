using K7.Server.Application.Features.Discovery.Commands.UpdateDiscoverySettings;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Commands.UpdateUserMediaRequestPolicy;

public class UpdateUserMediaRequestPolicyCommandValidator : AbstractValidator<UpdateUserMediaRequestPolicyCommand>
{
    public UpdateUserMediaRequestPolicyCommandValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
        RuleFor(x => x.Policy).NotNull();
        When(x => x.Policy is not null, () =>
        {
            RuleFor(x => x.Policy.Quotas)
                .NotNull()
                .Must(quotas => quotas.Keys.All(kind => MediaRequestQuotaKinds.All.Contains(kind)))
                .WithMessage("Unknown kind of quota.")
                .Must(quotas => quotas.Values.All(BeValid))
                .WithMessage($"A quota of its own needs a limit from 1 to {UpdateDiscoverySettingsCommandValidator.MaxQuotaLimit} and a period from 1 to {UpdateDiscoverySettingsCommandValidator.MaxQuotaDays} days.");
            RuleFor(x => x.Policy.MovieRights)
                .Must(rights => rights!.Count <= MediaRequestRights.Movies.Count && rights.All(r => MediaRequestRights.Movies.Contains(r)))
                .When(x => x.Policy.MovieRights is not null)
                .WithMessage("Unknown movie right.");
            RuleFor(x => x.Policy.MusicRights)
                .Must(rights => rights!.Count <= MediaRequestRights.Music.Count && rights.All(r => MediaRequestRights.Music.Contains(r)))
                .When(x => x.Policy.MusicRights is not null)
                .WithMessage("Unknown music right.");
            RuleFor(x => x.Policy.SerieRights)
                .Must(rights => rights!.Count <= MediaRequestRights.Series.Count && rights.All(r => MediaRequestRights.Series.Contains(r)))
                .When(x => x.Policy.SerieRights is not null)
                .WithMessage("Unknown series right.");
            RuleFor(x => x.Policy.AdvancedRights)
                .Must(rights => rights!.Count <= MediaRequestRights.Advanced.Count && rights.All(r => MediaRequestRights.Advanced.Contains(r)))
                .When(x => x.Policy.AdvancedRights is not null)
                .WithMessage("Unknown advanced right.");
            RuleFor(x => x.Policy.AutoApprovalRights)
                .Must(rights => rights!.Count <= MediaRequestRights.AutoApproval.Count && rights.All(r => MediaRequestRights.AutoApproval.Contains(r)))
                .When(x => x.Policy.AutoApprovalRights is not null)
                .WithMessage("Unknown auto-approval right.");
            RuleFor(x => x.Policy.DiscoverRights)
                .Must(rights => rights!.Count <= MediaRequestRights.Discover.Count && rights.All(r => MediaRequestRights.Discover.Contains(r)))
                .When(x => x.Policy.DiscoverRights is not null)
                .WithMessage("Unknown kind of Discover.");
        });
    }

    private static bool BeValid(MediaRequestQuotaOverrideDto? quota) =>
        quota is not null
        && Enum.IsDefined(quota.Mode)
        && (quota.Mode != MediaRequestQuotaMode.Custom
            || (quota.Limit is >= 1 and <= UpdateDiscoverySettingsCommandValidator.MaxQuotaLimit
                && quota.Days is >= 1 and <= UpdateDiscoverySettingsCommandValidator.MaxQuotaDays));
}
