using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Components;

/// <summary>
/// The libraries of one type, each with where its requests go: a service, a root folder and a
/// quality profile, a default library per type. A library without a destination is not
/// offered when asking. Each service a destination names is read once, to tell a service that
/// does not answer and a folder or a profile it no longer lists. Changes go back to the page,
/// saved with its action bar.
/// </summary>
public partial class LibraryDestinationList
{
    private readonly Dictionary<string, ArrConnectionResultDto> _options = [];
    private readonly HashSet<string> _reading = [];

    /// <summary>How a destination stands against what its service lists.</summary>
    public enum DestinationState
    {
        Ok,
        Unknown,
        Unreachable,
        ServiceMissing,
        FolderMissing,
        ProfileMissing
    }

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;

    [Parameter, EditorRequired] public LibraryMediaType MediaType { get; set; }

    /// <summary>Every library of the server: only the ones of <see cref="MediaType"/> show.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<AdminDestinationLibraryDto> Libraries { get; set; } = [];

    /// <summary>Every service set up on the server, without keys.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<MediaServiceDto> Services { get; set; } = [];

    /// <summary>The whole list again, with the change made.</summary>
    [Parameter] public EventCallback<IReadOnlyList<AdminDestinationLibraryDto>> LibrariesChanged { get; set; }

    private static string ServicesHref => AdminMediaServicesPanel.BasePath;

    private string TestId => MediaType switch
    {
        LibraryMediaType.Serie => "serie",
        LibraryMediaType.Music => "music",
        _ => "movie"
    };

    private string Icon => MediaType switch
    {
        LibraryMediaType.Serie => Phosphor.Television,
        LibraryMediaType.Music => Phosphor.MusicNotes,
        _ => Phosphor.FilmSlate
    };

    private List<AdminDestinationLibraryDto> OfType => [.. Libraries.Where(l => l.MediaType == MediaType)];

    private List<MediaServiceDto> Candidates => [.. Services.Where(s => LibraryDestinationRules.Fits(s, MediaType))];

    /// <summary>The services a destination names that did not answer.</summary>
    private IEnumerable<MediaServiceDto> UnreachableServices =>
        UsedServices.Where(s => _options.TryGetValue(s.Id, out var result) && !result.Success);

    private IEnumerable<MediaServiceDto> UsedServices =>
        Candidates.Where(s => OfType.Any(l => l.Destination?.ServiceId == s.Id));

    protected override async Task OnParametersSetAsync()
    {
        // A service is read once for the whole list; Retry reads it again.
        foreach (var service in UsedServices.Where(s => !_options.ContainsKey(s.Id) && !_reading.Contains(s.Id)).ToList())
            await ReadAsync(service);
    }

    private MediaServiceDto? ServiceOf(LibraryDestinationDto? destination) =>
        destination is null ? null : Services.FirstOrDefault(s => s.Id == destination.ServiceId);

    /// <summary>What the line under a library says: where it goes, or that it is not linked.</summary>
    private string Summary(AdminDestinationLibraryDto library)
    {
        if (library.IsFederated)
            return L["Federated"];
        if (library.Destination is not { } destination)
            return L["NotLinkedHint"];

        var service = ServiceOf(destination)?.Name ?? destination.ServiceId;
        var profile = ProfileName(destination);
        return string.Join(" - ", new[] { service, destination.RootFolderPath, profile }.Where(part => !string.IsNullOrEmpty(part)));
    }

    // The name the service gives now, else the one kept when it was chosen.
    private string? ProfileName(LibraryDestinationDto destination) =>
        _options.TryGetValue(destination.ServiceId, out var result) && result.Success
            ? result.QualityProfiles.FirstOrDefault(p => p.Id == destination.QualityProfileId)?.Name ?? destination.QualityProfileName
            : destination.QualityProfileName;

    /// <summary>Compares a destination with what its service listed.</summary>
    public DestinationState StateOf(LibraryDestinationDto destination)
    {
        if (ServiceOf(destination) is null)
            return DestinationState.ServiceMissing;
        if (!_options.TryGetValue(destination.ServiceId, out var result))
            return DestinationState.Unknown;
        if (!result.Success)
            return DestinationState.Unreachable;
        if (!result.RootFolders.Contains(destination.RootFolderPath))
            return DestinationState.FolderMissing;
        if (result.QualityProfiles.All(p => p.Id != destination.QualityProfileId)
            || (destination.MetadataProfileId is { } metadata && result.MetadataProfiles.All(p => p.Id != metadata)))
            return DestinationState.ProfileMissing;
        return DestinationState.Ok;
    }

    private async Task ReadAsync(MediaServiceDto service)
    {
        _reading.Add(service.Id);
        try
        {
            _options[service.Id] = await Discovery.GetArrConnectionOptionsAsync(new ArrConnectionRequest
            {
                BaseUrl = service.BaseUrl,
                Kind = service.Kind,
                ServiceId = service.Id
            }) ?? new ArrConnectionResultDto { Success = false };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _options[service.Id] = new ArrConnectionResultDto { Success = false, Error = ex.Message };
        }
        finally
        {
            _reading.Remove(service.Id);
        }
    }

    private async Task OpenAsync(AdminDestinationLibraryDto library)
    {
        if (library.IsFederated || Candidates.Count == 0)
            return;

        var others = OfType.Count(l => l.LibraryId != library.LibraryId && l.Destination is not null);
        var parameters = new K7DialogParameters<LibraryDestinationDialog>
        {
            { x => x.Library, library },
            { x => x.Services, Candidates },
            { x => x.OtherDestinations, others }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<LibraryDestinationDialog>(
            string.Format(L["DialogTitle"], library.Title), parameters, options);
        var result = await dialog.Result;
        if (result is not { Canceled: false, Data: LibraryDestinationDialogResult chosen })
            return;

        // The service may have been read anew by the dialog: its lists are kept for the rows.
        if (chosen.Options is { } read && chosen.Destination is { } picked)
            _options[picked.ServiceId] = read;

        await LibrariesChanged.InvokeAsync(Apply(Libraries, MediaType, library.LibraryId, chosen.Destination));
    }

    /// <summary>
    /// The libraries with the destination of one of them replaced. One default per type: a new
    /// default takes the place of the old one, the first destination of a type is the default,
    /// and removing the default makes the first one left the default.
    /// </summary>
    public static IReadOnlyList<AdminDestinationLibraryDto> Apply(
        IReadOnlyList<AdminDestinationLibraryDto> libraries, LibraryMediaType mediaType, Guid libraryId, LibraryDestinationDto? destination)
    {
        var list = libraries
            .Select(l => l.LibraryId == libraryId ? l with { Destination = destination } : l)
            .ToList();

        if (destination is { IsDefault: true })
        {
            list = [.. list.Select(l => l.MediaType == mediaType && l.LibraryId != libraryId && l.Destination is { IsDefault: true }
                ? l with { Destination = l.Destination with { IsDefault = false } }
                : l)];
        }

        var linked = list.Where(l => l.MediaType == mediaType && l.Destination is not null).ToList();
        if (linked.Count > 0 && !linked.Any(l => l.Destination!.IsDefault))
        {
            var first = linked[0];
            list = [.. list.Select(l => l.LibraryId == first.LibraryId ? l with { Destination = l.Destination! with { IsDefault = true } } : l)];
        }

        return list;
    }
}
