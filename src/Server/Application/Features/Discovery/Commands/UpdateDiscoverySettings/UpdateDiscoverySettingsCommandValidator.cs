using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Commands.UpdateDiscoverySettings;

public class UpdateDiscoverySettingsCommandValidator : AbstractValidator<UpdateDiscoverySettingsCommand>
{
    public const int MaxQuotaLimit = 1000;
    public const int MaxQuotaDays = 365;
    public const int MaxServices = 20;

    public UpdateDiscoverySettingsCommandValidator()
    {
        RuleFor(x => x.Settings).NotNull();
        When(x => x.Settings is not null, () =>
        {
            RuleFor(x => x.Settings.MovieQuotaLimit).InclusiveBetween(0, MaxQuotaLimit);
            RuleFor(x => x.Settings.SerieQuotaLimit).InclusiveBetween(0, MaxQuotaLimit);
            RuleFor(x => x.Settings.MovieQuotaDays).InclusiveBetween(1, MaxQuotaDays);
            RuleFor(x => x.Settings.SerieQuotaDays).InclusiveBetween(1, MaxQuotaDays);
            RuleFor(x => x.Settings.MusicQuotaLimit).InclusiveBetween(0, MaxQuotaLimit);
            RuleFor(x => x.Settings.MusicQuotaDays).InclusiveBetween(1, MaxQuotaDays);
            RuleFor(x => x.Settings.ArtistQuotaLimit).InclusiveBetween(0, MaxQuotaLimit);
            RuleFor(x => x.Settings.ArtistQuotaDays).InclusiveBetween(1, MaxQuotaDays);
            RuleFor(x => x.Settings.MovieApprovalThreshold).Must(ApprovalThresholdRules.IsValid);
            RuleFor(x => x.Settings.SerieApprovalThreshold).Must(ApprovalThresholdRules.IsValid);
            RuleFor(x => x.Settings.MusicApprovalThreshold).Must(ApprovalThresholdRules.IsValid);
            RuleFor(x => x.Settings.CatalogCacheHours)
                .Must(hours => DiscoveryCacheRules.Choices.Contains(hours))
                .WithMessage("Unknown cache duration.");
            RuleFor(x => x.Settings.Services).NotNull();
            RuleFor(x => x.Settings.DefaultRequestRights).NotNull();
            RuleFor(x => x.Settings.DefaultRequestRights.Movies)
                .NotNull()
                .Must(rights => rights.Count <= MediaRequestRights.Movies.Count && rights.All(r => MediaRequestRights.Movies.Contains(r)))
                .WithMessage("Unknown movie right.")
                .When(x => x.Settings.DefaultRequestRights is not null);
            RuleFor(x => x.Settings.DefaultRequestRights.Music)
                .NotNull()
                .Must(rights => rights.Count <= MediaRequestRights.Music.Count && rights.All(r => MediaRequestRights.Music.Contains(r)))
                .WithMessage("Unknown music right.")
                .When(x => x.Settings.DefaultRequestRights is not null);
            RuleFor(x => x.Settings.DefaultRequestRights.Series)
                .NotNull()
                .Must(rights => rights.Count <= MediaRequestRights.Series.Count && rights.All(r => MediaRequestRights.Series.Contains(r)))
                .WithMessage("Unknown series right.")
                .When(x => x.Settings.DefaultRequestRights is not null);
            RuleFor(x => x.Settings.DefaultRequestRights.Advanced)
                .NotNull()
                .Must(rights => rights.Count <= MediaRequestRights.Advanced.Count && rights.All(r => MediaRequestRights.Advanced.Contains(r)))
                .WithMessage("Unknown advanced right.")
                .When(x => x.Settings.DefaultRequestRights is not null);
            RuleFor(x => x.Settings.DefaultRequestRights.AutoApproval)
                .Must(rights => rights!.Count <= MediaRequestRights.AutoApproval.Count && rights.All(r => MediaRequestRights.AutoApproval.Contains(r)))
                .WithMessage("Unknown auto-approval right.")
                .When(x => x.Settings.DefaultRequestRights is { AutoApproval: not null });
        });
        When(x => x.Settings is { Services: not null }, () =>
        {
            RuleFor(x => x.Settings.Services)
                .Must(services => services.Count <= MaxServices)
                .WithMessage("Too many services.")
                .Must(services => services.All(BeComplete))
                .WithMessage("A service needs a known kind, a name, an http(s) address and an API key.")
                .Must(services => services.Select(s => s?.Id).Distinct().Count() == services.Count)
                .WithMessage("Two services have the same id.");
        });
    }

    private static bool BeComplete(MediaServiceDto? service) =>
        service is not null
        && MediaServiceKinds.IsValidId(service.Id)
        && MediaServiceKinds.All.Contains(service.Kind)
        && service.Name is { Length: <= MediaServiceKinds.MaxNameLength }
        && Uri.TryCreate(service.BaseUrl?.Trim(), UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && (!string.IsNullOrWhiteSpace(service.ApiKey) || service.HasApiKey);
}
