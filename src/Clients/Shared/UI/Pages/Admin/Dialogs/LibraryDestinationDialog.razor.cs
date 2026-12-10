using K7.Clients.Shared.UI.Components;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Dialogs;

/// <summary>What the destination dialog closes with: the destination to keep, or null to unlink the library.</summary>
/// <param name="Options">What the service listed, when the dialog read it.</param>
public sealed record LibraryDestinationDialogResult(LibraryDestinationDto? Destination, ArrConnectionResultDto? Options = null);

/// <summary>
/// Chooses where the requests of one library go: a service that fills its type, then a root
/// folder, a quality profile (and a metadata profile for Lidarr, a series type for Sonarr)
/// among what that service lists. Validate closes with the destination, Remove unlinks the
/// library, Cancel changes nothing. Nothing is saved here: the page saves.
/// </summary>
public partial class LibraryDestinationDialog
{
    private string? _serviceId;
    private string _rootFolder = "";
    private int _profileId;
    private int _metadataProfileId;
    private string _seriesType = SonarrSeriesTypes.Standard;
    private bool _isDefault;
    private ArrConnectionResultDto? _options;
    private string? _readServiceId;
    private bool _loading;
    private AdminDestinationLibraryDto? _source;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;

    [Parameter, EditorRequired] public AdminDestinationLibraryDto Library { get; set; } = null!;

    /// <summary>The services that can fill the type of the library.</summary>
    [Parameter, EditorRequired] public IReadOnlyList<MediaServiceDto> Services { get; set; } = [];

    /// <summary>The libraries of the same type that have a destination, this one aside.</summary>
    [Parameter] public int OtherDestinations { get; set; }

    private MediaServiceDto? Selected => Services.FirstOrDefault(s => s.Id == _serviceId);

    private LibraryDestinationDto? Saved => Library.Destination;

    /// <summary>The saved service, unchanged: its saved values are kept when it does not answer.</summary>
    private bool IsSavedService => Saved is not null && Saved.ServiceId == _serviceId;

    private bool Unreachable => _options is { Success: false };

    /// <summary>The service does not answer: what was saved stays as it is.</summary>
    private bool Locked => _loading || Unreachable;

    private bool IsSonarr => Selected?.Kind == MediaServiceKinds.Sonarr;

    private bool NeedsMetadataProfile => MediaServiceKinds.NeedsMetadataProfile(Selected?.Kind);

    private string DefaultHint =>
        OtherDestinations == 0
            ? L["DefaultOnly"]
            : Saved is { IsDefault: true } && !_isDefault ? L["DefaultMoves"] : L["DefaultHint"];

    private bool Listed => _options is { Success: true };

    private IReadOnlyList<string> RootFolders =>
        WithSaved(Listed ? _options!.RootFolders : [], _rootFolder, f => f, (list, value) => [.. list, value]);

    private IReadOnlyList<ArrQualityProfileDto> QualityProfiles =>
        WithSaved(Listed ? _options!.QualityProfiles : [], _profileId, p => p.Id,
            (list, id) => [.. list, new ArrQualityProfileDto { Id = id, Name = SavedProfileName(id) }]);

    private IReadOnlyList<ArrQualityProfileDto> MetadataProfiles =>
        WithSaved(Listed ? _options!.MetadataProfiles : [], _metadataProfileId, p => p.Id,
            (list, id) => [.. list, new ArrQualityProfileDto { Id = id, Name = string.Format(L["ProfileById"], id) }]);

    private bool IsFolderGone(string folder) => Listed && !_options!.RootFolders.Contains(folder);

    private bool IsProfileGone(int id) => Listed && _options!.QualityProfiles.All(p => p.Id != id);

    private bool IsMetadataGone(int id) => Listed && _options!.MetadataProfiles.All(p => p.Id != id);

    /// <summary>Why Validate is off, when a field is missing or no longer listed by the service.</summary>
    private string? Problem
    {
        get
        {
            if (_loading || Selected is null)
                return null;
            if (string.IsNullOrEmpty(_rootFolder) || _profileId <= 0 || (NeedsMetadataProfile && _metadataProfileId <= 0))
                return Unreachable && !IsSavedService ? L["UnreachableNew"] : L["Incomplete"];
            if (IsFolderGone(_rootFolder) || IsProfileGone(_profileId) || (NeedsMetadataProfile && IsMetadataGone(_metadataProfileId)))
                return L["GoneChoose"];
            return null;
        }
    }

    private bool CanSave => !_loading && Selected is not null && Problem is null;

    protected override async Task OnParametersSetAsync()
    {
        if (ReferenceEquals(_source, Library))
            return;

        _source = Library;
        var saved = Library.Destination;
        _serviceId = saved?.ServiceId is { } id && Services.Any(s => s.Id == id) ? id : Services.FirstOrDefault()?.Id;
        _rootFolder = saved is not null && saved.ServiceId == _serviceId ? saved.RootFolderPath : "";
        _profileId = saved is not null && saved.ServiceId == _serviceId ? saved.QualityProfileId : 0;
        _metadataProfileId = saved is not null && saved.ServiceId == _serviceId ? saved.MetadataProfileId ?? 0 : 0;
        _seriesType = SonarrSeriesTypes.Normalize(saved?.SeriesType);
        _isDefault = saved?.IsDefault ?? OtherDestinations == 0;
        if (OtherDestinations == 0)
            _isDefault = true;

        await ReadAsync();
    }

    private string SeriesTypeLabel(string type) => type switch
    {
        SonarrSeriesTypes.Anime => L["SeriesTypeAnime"],
        SonarrSeriesTypes.Daily => L["SeriesTypeDaily"],
        _ => L["SeriesTypeStandard"]
    };

    // A saved profile the service does not list stays in the list, under the name kept with it.
    private string SavedProfileName(int id) =>
        IsSavedService && Saved!.QualityProfileId == id && !string.IsNullOrEmpty(Saved.QualityProfileName)
            ? Saved.QualityProfileName
            : string.Format(L["ProfileById"], id);

    private static IReadOnlyList<T> WithSaved<T, TKey>(
        IReadOnlyList<T> listed, TKey saved, Func<T, TKey> key, Func<IReadOnlyList<T>, TKey, IReadOnlyList<T>> add)
    {
        if (EqualityComparer<TKey>.Default.Equals(saved, default) || saved is "" || listed.Any(item => EqualityComparer<TKey>.Default.Equals(key(item), saved)))
            return listed;
        return add(listed, saved);
    }

    /// <summary>A folder and profiles belong to one service: another service starts without them.</summary>
    private async Task SetServiceAsync(string? serviceId)
    {
        if (string.IsNullOrEmpty(serviceId) || serviceId == _serviceId)
            return;

        _serviceId = serviceId;
        var saved = IsSavedService ? Saved : null;
        _rootFolder = saved?.RootFolderPath ?? "";
        _profileId = saved?.QualityProfileId ?? 0;
        _metadataProfileId = saved?.MetadataProfileId ?? 0;
        await ReadAsync();
    }

    private async Task ReadAsync()
    {
        if (Selected is not { } service)
            return;

        _loading = true;
        _readServiceId = service.Id;
        try
        {
            _options = await Discovery.GetArrConnectionOptionsAsync(new ArrConnectionRequest
            {
                BaseUrl = service.BaseUrl,
                Kind = service.Kind,
                ServiceId = service.Id
            }) ?? new ArrConnectionResultDto { Success = false };
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _options = new ArrConnectionResultDto { Success = false, Error = ex.Message };
        }
        finally
        {
            _loading = false;
        }

        // A single choice is taken: the administrator has nothing to pick.
        if (_options is { Success: true } listed)
        {
            if (string.IsNullOrEmpty(_rootFolder) && listed.RootFolders.Count == 1)
                _rootFolder = listed.RootFolders[0];
            if (_profileId == 0 && listed.QualityProfiles.Count == 1)
                _profileId = listed.QualityProfiles[0].Id;
            if (NeedsMetadataProfile && _metadataProfileId == 0 && listed.MetadataProfiles.Count == 1)
                _metadataProfileId = listed.MetadataProfiles[0].Id;
        }
    }

    private void Cancel() => Dialog.Cancel();

    private void Remove() => Dialog.Close(K7DialogResult.Ok(new LibraryDestinationDialogResult(null)));

    private void Save()
    {
        if (!CanSave || Selected is not { } service)
            return;

        var profileName = Listed
            ? _options!.QualityProfiles.FirstOrDefault(p => p.Id == _profileId)?.Name
            : IsSavedService ? Saved!.QualityProfileName : null;
        var destination = new LibraryDestinationDto
        {
            LibraryId = Library.LibraryId,
            ServiceId = service.Id,
            RootFolderPath = _rootFolder,
            QualityProfileId = _profileId,
            QualityProfileName = profileName,
            MetadataProfileId = NeedsMetadataProfile ? _metadataProfileId : null,
            SeriesType = IsSonarr ? _seriesType : null,
            IsDefault = _isDefault || OtherDestinations == 0
        };
        Dialog.Close(K7DialogResult.Ok(new LibraryDestinationDialogResult(
            destination, _readServiceId == service.Id ? _options : null)));
    }
}
