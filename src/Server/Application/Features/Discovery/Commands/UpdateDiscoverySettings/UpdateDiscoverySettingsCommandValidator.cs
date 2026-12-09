using K7.Server.Domain.Enums;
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
            RuleFor(x => x.Settings.CatalogCacheHours)
                .Must(hours => DiscoveryCacheRules.Choices.Contains(hours))
                .WithMessage("Unknown cache duration.");
            RuleFor(x => x.Settings.Services).NotNull();
            RuleFor(x => x.Settings.MovieRoute).NotNull();
            RuleFor(x => x.Settings.SerieRoute).NotNull();
            RuleFor(x => x.Settings.MusicRoute).NotNull();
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
        });
        When(x => x.Settings is { Services: not null, MovieRoute: not null, SerieRoute: not null, MusicRoute: not null }, () =>
        {
            RuleFor(x => x.Settings.Services)
                .Must(services => services.Count <= MaxServices)
                .WithMessage("Too many services.")
                .Must(services => services.All(BeComplete))
                .WithMessage("A service needs a known kind, a name, an http(s) address and an API key.")
                .Must(services => services.Select(s => s?.Id).Distinct().Count() == services.Count)
                .WithMessage("Two services have the same id.");
            RuleFor(x => x.Settings)
                .Must(settings => BeUsable(settings.MovieRoute, MediaType.Movie, settings.Services))
                .WithMessage("The service chosen for movies must be one that takes movies, with a quality profile and a root folder.")
                .Must(settings => BeUsable(settings.SerieRoute, MediaType.Serie, settings.Services))
                .WithMessage("The service chosen for series must be one that takes series, with a quality profile and a root folder.")
                .Must(settings => BeUsable(settings.MusicRoute, MediaType.MusicAlbum, settings.Services))
                .WithMessage("The service chosen for music must be one that takes albums, with a quality profile, a metadata profile and a root folder.");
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

    // No service chosen is a valid choice: an administrator then adds the titles.
    private static bool BeUsable(MediaServiceRouteDto route, MediaType mediaType, List<MediaServiceDto> services)
    {
        if (string.IsNullOrWhiteSpace(route.ServiceId))
            return true;

        return services.FirstOrDefault(s => s?.Id == route.ServiceId.Trim()) is { } service
            && MediaServiceKinds.Supports(service.Kind, mediaType)
            && route.QualityProfileId > 0
            && (!MediaServiceKinds.NeedsMetadataProfile(service.Kind) || route.MetadataProfileId > 0)
            && !string.IsNullOrWhiteSpace(route.RootFolderPath);
    }
}
