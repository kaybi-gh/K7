using FluentValidation.Results;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Commands.UpdateLibraryDestinations;

/// <summary>
/// Replaces the destinations of one type of library: a library left out is no longer linked.
/// Only local libraries of that type can be linked, each to a service that fills that type.
/// With at least one destination there is exactly one default: the first listed when none is
/// marked. Pending requests keep the library they were given.
/// </summary>
[Authorize(Roles = Roles.Administrator)]
public record UpdateLibraryDestinationsCommand(LibraryMediaType MediaType, List<LibraryDestinationDto> Destinations) : IRequest;

public class UpdateLibraryDestinationsCommandHandler(IApplicationDbContext context, IDiscoverySettingsService settingsService)
    : IRequestHandler<UpdateLibraryDestinationsCommand>
{
    public const string NotLinkable = "This library cannot be linked: it is not a local library of this type.";
    public const string WrongService = "This service does not exist or cannot fill a library of this type.";

    public async Task Handle(UpdateLibraryDestinationsCommand command, CancellationToken cancellationToken)
    {
        var ids = command.Destinations.Select(d => d.LibraryId).ToList();
        var linkable = (await context.Libraries
                .AsNoTracking()
                .Where(l => ids.Contains(l.Id) && l.MediaType == command.MediaType && l.PeerServerId == null)
                .Select(l => l.Id)
                .ToListAsync(cancellationToken))
            .ToHashSet();
        var services = (await settingsService.GetAsync(cancellationToken)).Services;

        var failures = new List<ValidationFailure>();
        for (var i = 0; i < command.Destinations.Count; i++)
        {
            var destination = command.Destinations[i];
            if (!linkable.Contains(destination.LibraryId))
                failures.Add(new ValidationFailure($"Destinations[{i}].LibraryId", NotLinkable));

            var service = services.FirstOrDefault(s => s.Id == destination.ServiceId);
            if (service is null || !LibraryDestinationRules.Fits(service, command.MediaType))
                failures.Add(new ValidationFailure($"Destinations[{i}].ServiceId", WrongService));
            else if (MediaServiceKinds.NeedsMetadataProfile(service.Kind) && destination.MetadataProfileId is not > 0)
                failures.Add(new ValidationFailure($"Destinations[{i}].MetadataProfileId", "Lidarr needs a metadata profile."));
        }

        if (failures.Count > 0)
            throw new Common.Exceptions.ValidationException(failures);

        var defaultId = command.Destinations.FirstOrDefault(d => d.IsDefault)?.LibraryId
            ?? command.Destinations.FirstOrDefault()?.LibraryId;
        var existing = await context.LibraryRequestDestinations
            .Where(d => d.MediaType == command.MediaType)
            .ToListAsync(cancellationToken);

        // The ones that stay are updated in place: their creation date is kept.
        context.LibraryRequestDestinations.RemoveRange(existing.Where(e => !ids.Contains(e.LibraryId)));
        foreach (var destination in command.Destinations)
        {
            var row = existing.FirstOrDefault(e => e.LibraryId == destination.LibraryId);
            var kind = services.First(s => s.Id == destination.ServiceId).Kind;
            if (row is null)
            {
                row = new LibraryRequestDestination
                {
                    Id = Guid.NewGuid(),
                    LibraryId = destination.LibraryId,
                    MediaType = command.MediaType,
                    ServiceId = destination.ServiceId,
                    RootFolderPath = destination.RootFolderPath.Trim(),
                    QualityProfileId = destination.QualityProfileId
                };
                context.LibraryRequestDestinations.Add(row);
            }

            row.ServiceId = destination.ServiceId;
            row.RootFolderPath = destination.RootFolderPath.Trim();
            row.QualityProfileId = destination.QualityProfileId;
            row.QualityProfileName = string.IsNullOrWhiteSpace(destination.QualityProfileName) ? null : destination.QualityProfileName.Trim();
            row.MetadataProfileId = MediaServiceKinds.NeedsMetadataProfile(kind) ? destination.MetadataProfileId : null;
            row.SeriesType = kind == MediaServiceKinds.Sonarr ? SonarrSeriesTypes.Normalize(destination.SeriesType) : null;
            row.IsDefault = false;
        }

        // The default moves in a second save: the index allows one default per type at any time.
        await context.SaveChangesAsync(cancellationToken);
        if (defaultId is { } id)
        {
            var row = await context.LibraryRequestDestinations.FirstAsync(d => d.LibraryId == id, cancellationToken);
            row.IsDefault = true;
            await context.SaveChangesAsync(cancellationToken);
        }
    }
}
