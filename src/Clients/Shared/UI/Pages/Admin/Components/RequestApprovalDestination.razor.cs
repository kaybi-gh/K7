using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Components;

/// <summary>
/// The library and the quality profile of a request an administrator is about to approve.
/// <see cref="Changes"/> holds what differs from the request: null library or profile keeps
/// the one of the request. The profiles are read from the service of the library chosen.
/// </summary>
public partial class RequestApprovalDestination
{
    private Guid? _shownFor;
    private Guid? _libraryId;
    private DestinationProfilesDto? _profiles;
    private int _profileId;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;

    /// <summary>The request waiting for approval.</summary>
    [Parameter, EditorRequired] public MediaRequestDto Request { get; set; } = null!;

    /// <summary>The linked local libraries of the kind of the request.</summary>
    [Parameter] public IReadOnlyList<AdminDestinationLibraryDto> Libraries { get; set; } = [];

    /// <summary>What the administrator changed, sent with Approve.</summary>
    [Parameter] public EventCallback<ApproveMediaRequestRequest> ChangesChanged { get; set; }

    protected override async Task OnParametersSetAsync()
    {
        if (_shownFor == Request.Id)
            return;

        // A library that lost its destination is not offered: the administrator picks another.
        _shownFor = Request.Id;
        _libraryId = Libraries.Any(l => l.LibraryId == Request.DestinationLibraryId) ? Request.DestinationLibraryId : null;
        await LoadProfilesAsync(Request.QualityProfileId);
    }

    private async Task SetLibraryAsync(Guid? libraryId)
    {
        _libraryId = libraryId;
        await LoadProfilesAsync(libraryId == Request.DestinationLibraryId ? Request.QualityProfileId : null);
        await NotifyAsync();
    }

    private async Task SetProfileAsync(int profileId)
    {
        _profileId = profileId;
        await NotifyAsync();
    }

    // The profile kept with the request is selected when it is still listed, else the one of the library.
    private async Task LoadProfilesAsync(int? keep)
    {
        _profiles = null;
        _profileId = 0;
        if (_libraryId is not { } libraryId)
            return;

        try
        {
            _profiles = await Discovery.GetDestinationProfilesAsync(libraryId) ?? new DestinationProfilesDto { Success = false };
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
        {
            _profiles = new DestinationProfilesDto { Success = false };
        }

        _profileId = keep is { } id && _profiles.Profiles.Any(p => p.Id == id) ? id : _profiles.DefaultProfileId;
    }

    private Task NotifyAsync()
    {
        var libraryChanged = _libraryId is not null && _libraryId != Request.DestinationLibraryId;
        var expected = libraryChanged ? _profiles?.DefaultProfileId : Request.QualityProfileId;
        int? profileId = _profiles is { Success: true } && _profileId > 0 && _profileId != expected ? _profileId : null;
        return ChangesChanged.InvokeAsync(new ApproveMediaRequestRequest
        {
            LibraryId = libraryChanged ? _libraryId : null,
            QualityProfileId = profileId
        });
    }
}
