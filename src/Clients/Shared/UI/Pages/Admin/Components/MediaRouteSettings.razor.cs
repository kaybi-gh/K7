using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Components;

/// <summary>
/// Which media service receives the approved requests of one kind of title, with the quality
/// profile and the root folder they are sent with, and the metadata profile for a service that has some. The services are set up once on their own
/// page; only the ones that can fetch this kind of title are offered. The two lists are read
/// from the chosen service as soon as it is chosen.
/// </summary>
public partial class MediaRouteSettings
{
    private ArrConnectionResultDto? _result;
    private string? _loadedServiceId;
    private bool _loading;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;

    [Parameter, EditorRequired] public MediaType MediaType { get; set; }

    /// <summary>Every service set up on the server.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<MediaServiceDto> Services { get; set; } = [];

    [Parameter, EditorRequired] public MediaServiceRouteDto Value { get; set; } = new();
    [Parameter] public EventCallback<MediaServiceRouteDto> ValueChanged { get; set; }

    private static string ServicesHref => AdminMediaServicesPanel.BasePath;

    private string TestId => MediaType switch
    {
        MediaType.Serie => "serie",
        MediaType.MusicAlbum or MediaType.MusicArtist => "music",
        _ => "movie"
    };

    private bool NeedsMetadataProfile => MediaServiceKinds.NeedsMetadataProfile(Selected?.Kind);

    private List<MediaServiceDto> Candidates =>
        [.. Services.Where(service => MediaServiceKinds.Supports(service.Kind, MediaType))];

    private MediaServiceDto? Selected =>
        string.IsNullOrEmpty(Value.ServiceId) ? null : Candidates.FirstOrDefault(service => service.Id == Value.ServiceId);

    /// <summary>The server refuses a route that names a service without a profile and a folder.</summary>
    private bool IsComplete =>
        Value.QualityProfileId > 0
        && !string.IsNullOrEmpty(Value.RootFolderPath)
        && (!NeedsMetadataProfile || Value.MetadataProfileId > 0);

    /// <summary>
    /// Profiles the service listed. Until they are read only the saved one is known, by its id:
    /// it stays in the list so the select does not lose it.
    /// </summary>
    private IReadOnlyList<ArrQualityProfileDto> Profiles
    {
        get
        {
            var profiles = _result is { Success: true } ? _result.QualityProfiles : [];
            if (Value.QualityProfileId == 0 || profiles.Any(p => p.Id == Value.QualityProfileId))
                return profiles;

            return
            [
                .. profiles,
                new ArrQualityProfileDto
                {
                    Id = Value.QualityProfileId,
                    Name = string.Format(L["ProfileById"], Value.QualityProfileId)
                }
            ];
        }
    }

    /// <summary>Same rule as <see cref="Profiles"/>, for the metadata profiles.</summary>
    private IReadOnlyList<ArrQualityProfileDto> MetadataProfiles
    {
        get
        {
            var profiles = _result is { Success: true } ? _result.MetadataProfiles : [];
            if (Value.MetadataProfileId == 0 || profiles.Any(p => p.Id == Value.MetadataProfileId))
                return profiles;

            return
            [
                .. profiles,
                new ArrQualityProfileDto
                {
                    Id = Value.MetadataProfileId,
                    Name = string.Format(L["ProfileById"], Value.MetadataProfileId)
                }
            ];
        }
    }

    private IReadOnlyList<string> RootFolders
    {
        get
        {
            var folders = _result is { Success: true } ? _result.RootFolders : [];
            if (string.IsNullOrEmpty(Value.RootFolderPath) || folders.Contains(Value.RootFolderPath))
                return folders;

            return [.. folders, Value.RootFolderPath];
        }
    }

    protected override async Task OnParametersSetAsync()
    {
        var serviceId = Selected?.Id;
        if (serviceId == _loadedServiceId)
            return;

        _loadedServiceId = serviceId;
        _result = null;
        if (serviceId is not null)
            await LoadChoicesAsync();
    }

    private Task UpdateAsync(MediaServiceRouteDto value) => ValueChanged.InvokeAsync(value);

    /// <summary>A profile and a folder belong to one service: another service starts without them.</summary>
    private Task SetServiceAsync(string? serviceId) =>
        UpdateAsync(string.IsNullOrEmpty(serviceId) ? new MediaServiceRouteDto() : new MediaServiceRouteDto { ServiceId = serviceId });

    private async Task LoadChoicesAsync()
    {
        if (Selected is not { } service)
            return;

        _loading = true;
        try
        {
            _result = await Discovery.GetArrConnectionOptionsAsync(new ArrConnectionRequest
            {
                BaseUrl = service.BaseUrl,
                ApiKey = service.ApiKey,
                Kind = service.Kind
            });
        }
        catch (Exception ex)
        {
            _result = new ArrConnectionResultDto { Success = false, Error = ex.Message };
        }
        finally
        {
            _loading = false;
        }
    }
}
