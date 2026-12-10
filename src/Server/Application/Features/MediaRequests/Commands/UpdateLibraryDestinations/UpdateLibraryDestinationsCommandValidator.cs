using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Commands.UpdateLibraryDestinations;

public class UpdateLibraryDestinationsCommandValidator : AbstractValidator<UpdateLibraryDestinationsCommand>
{
    public const int MaxDestinations = 200;

    public UpdateLibraryDestinationsCommandValidator()
    {
        RuleFor(x => x.MediaType).IsInEnum();
        RuleFor(x => x.Destinations)
            .NotNull()
            .Must(destinations => destinations.Count <= MaxDestinations)
            .WithMessage("Too many destinations.")
            .Must(destinations => destinations.Select(d => d?.LibraryId).Distinct().Count() == destinations.Count)
            .WithMessage("A library has one destination.")
            .Must(destinations => destinations.Count(d => d?.IsDefault == true) <= 1)
            .WithMessage("A type has one default library.");
        RuleForEach(x => x.Destinations).ChildRules(destination =>
        {
            destination.RuleFor(d => d.LibraryId).NotEmpty();
            destination.RuleFor(d => d.ServiceId).Must(MediaServiceKinds.IsValidId).WithMessage("Unknown service.");
            destination.RuleFor(d => d.RootFolderPath).NotEmpty().MaximumLength(LibraryDestinationRules.MaxRootFolderLength);
            destination.RuleFor(d => d.QualityProfileId).GreaterThan(0);
            destination.RuleFor(d => d.QualityProfileName).MaximumLength(LibraryDestinationRules.MaxProfileNameLength);
            destination.RuleFor(d => d.MetadataProfileId).GreaterThan(0).When(d => d.MetadataProfileId is not null);
            destination.RuleFor(d => d.SeriesType)
                .Must(type => SonarrSeriesTypes.All.Contains(type!))
                .WithMessage("Unknown series type.")
                .When(d => d.SeriesType is not null);
        });
    }
}
