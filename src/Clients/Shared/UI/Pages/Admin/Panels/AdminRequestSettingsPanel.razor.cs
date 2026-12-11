using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace K7.Clients.Shared.UI.Pages.Admin.Panels;

/// <summary>
/// The settings of the requests: the switches, the quotas, the rights an account gets by
/// default, and where the requests of each library go. It saves the same settings as the
/// Discovery page and the services page, and only overwrites its own fields; the destinations
/// of a type of library are saved on their own, when they changed.
/// </summary>
public partial class AdminRequestSettingsPanel
{
    public const string BasePath = "/admin/requests/settings";
    public const string GeneralSection = "general";
    public const string QuotasSection = "quotas";
    public const string RightsSection = "rights";
    public const string MoviesSection = "movies";
    public const string SeriesSection = "series";
    public const string MusicSection = "music";

    // The list of the accounts: each sheet can set quotas and rights of its own.
    public const string UsersPath = "/admin/users";

    /// <summary>The settings of the Discover page, where requests start.</summary>
    public const string DiscoverSettingsPath = AdminDiscoverRowsPanel.BasePath;

    // Same bounds as the server.
    private const int MaxQuotaLimit = 1000;
    private const int MaxQuotaDays = 365;

    private static readonly SectionItem[] Sections =
    [
        new(GeneralSection, Phosphor.ToggleRight, "GeneralTitle", "GeneralDescription"),
        new(QuotasSection, Phosphor.Gauge, "QuotasTitle", "QuotasDescription"),
        new(RightsSection, Phosphor.UserCheck, "RightsTitle", "RightsDescription"),
        new(MoviesSection, Phosphor.FilmSlate, "MoviesTitle", "MoviesDescription"),
        new(SeriesSection, Phosphor.Television, "SeriesTitle", "SeriesDescription"),
        new(MusicSection, Phosphor.MusicNotes, "MusicTitle", "MusicDescription")
    ];

    private static readonly LibraryMediaType[] DestinationTypes = [LibraryMediaType.Movie, LibraryMediaType.Serie, LibraryMediaType.Music];

    private static readonly IReadOnlyList<MediaType> AllKinds = DiscoverKinds.Available(true, true, true);

    private readonly SettingsFormTracker<DiscoverySettingsDto> _formTracker = new();
    private DiscoverySettingsDto? _settings;
    private IReadOnlyList<AdminDestinationLibraryDto> _libraries = [];
    private IReadOnlyList<AdminDestinationLibraryDto> _savedLibraries = [];
    private bool _loading = true;
    private bool _saving;

    [Inject] private IDiscoveryService Discovery { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    /// <summary>Group of settings from the address. None shows the index, plus the first group on wide screens.</summary>
    [Parameter] public string? Section { get; set; }

    /// <summary>
    /// The groups to show. With only the problem reports on, the quotas, rights and routes of
    /// the requests have nothing to do: only the general group is left.
    /// </summary>
    private IEnumerable<SectionItem> VisibleSections =>
        _settings is { RequestsEnabled: false, IssuesEnabled: true }
            ? Sections.Where(s => s.Key == GeneralSection)
            : Sections;

    /// <summary>The group from the address when it names one that shows, else the first.</summary>
    private string ActiveSection =>
        VisibleSections.FirstOrDefault(s => s.Key.Equals(Section, StringComparison.OrdinalIgnoreCase))?.Key ?? GeneralSection;

    private bool IsSectionOpen => !string.IsNullOrEmpty(Section);

    private bool IsDirty => _settings is not null && (_formTracker.IsDirty(_settings) || ChangedDestinationTypes.Count > 0);

    /// <summary>The types of library whose destinations were changed and not saved.</summary>
    private List<LibraryMediaType> ChangedDestinationTypes =>
        [.. DestinationTypes.Where(type => !DestinationsOf(_libraries, type).SequenceEqual(DestinationsOf(_savedLibraries, type)))];

    /// <summary>The kinds of media that can be requested, as the settings being edited say.</summary>
    private IReadOnlyList<MediaType> RequestableKinds =>
        _settings is { } settings
            ? DiscoverKinds.Available(settings.MovieRequestsEnabled, settings.SerieRequestsEnabled, settings.MusicRequestsEnabled)
            : [];

    /// <summary>The address of one group of these settings.</summary>
    public static string SectionHref(string section) => $"{BasePath}/{section}";

    protected override Task OnInitializedAsync() => LoadAsync();

    private string GetSectionTitle(string section) =>
        L[Sections.First(s => s.Key == section).TitleKey];

    private string KindLabel(MediaType kind) => kind switch
    {
        MediaType.Serie => L["KindSeries"],
        MediaType.MusicAlbum => L["KindMusic"],
        _ => L["KindMovies"]
    };

    private string RightLabel(string right) => right switch
    {
        MediaRequestRights.MusicDiscography => L["RightMusicDiscography"],
        MediaRequestRights.MusicAlbum => L["RightMusicAlbum"],
        MediaRequestRights.MusicFollow => L["RightMusicFollow"],
        MediaRequestRights.MusicKindAlbum => L["RightMusicKindAlbum"],
        MediaRequestRights.MusicKindEp => L["RightMusicKindEp"],
        MediaRequestRights.MusicKindSingle => L["RightMusicKindSingle"],
        MediaRequestRights.SerieWhole => L["RightSerieWhole"],
        MediaRequestRights.SerieSeason => L["RightSerieSeason"],
        MediaRequestRights.SerieUpcoming => L["RightSerieUpcoming"],
        MediaRequestRights.SerieWatching => L["RightSerieWatching"],
        MediaRequestRights.MovieAuto => L["KindMovies"],
        MediaRequestRights.SerieAuto => L["KindSeries"],
        MediaRequestRights.MusicAuto => L["KindMusic"],
        _ => right
    };

    private async Task LoadAsync()
    {
        _loading = true;
        try
        {
            _settings = await Discovery.GetDiscoverySettingsAsync();
            _formTracker.Capture(_settings);
            _libraries = _savedLibraries = (await Discovery.GetRequestDestinationsAsync()).Libraries;
        }
        catch (Exception ex)
        {
            // No fallback to default values: saving them would overwrite the real settings.
            _settings = null;
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _loading = false;
        }
    }

    private static IEnumerable<LibraryDestinationDto> DestinationsOf(IReadOnlyList<AdminDestinationLibraryDto> libraries, LibraryMediaType type) =>
        libraries.Where(l => l.MediaType == type && l.Destination is not null).Select(l => l.Destination!).OrderBy(d => d.LibraryId);

    private void SetLibraries(IReadOnlyList<AdminDestinationLibraryDto> libraries) => _libraries = libraries;

    private static int Limit(int value) => Math.Clamp(value, 0, MaxQuotaLimit);

    private static int Days(int value) => Math.Clamp(value, 1, MaxQuotaDays);

    // Off, or two accounts at least: one account is the request itself.
    private static int Threshold(int value) =>
        value <= ApprovalThresholdRules.Off ? ApprovalThresholdRules.Off : Math.Clamp(value, ApprovalThresholdRules.Min, ApprovalThresholdRules.Max);

    private void Update(Func<DiscoverySettingsDto, DiscoverySettingsDto> update)
    {
        if (_settings is null)
            return;

        _settings = update(_settings);
    }

    // One select for the three switches of the kinds: the settings keep their booleans.
    private void SetRequestableKinds(IReadOnlyList<MediaType> kinds) =>
        Update(s => s with
        {
            MovieRequestsEnabled = kinds.Contains(MediaType.Movie),
            SerieRequestsEnabled = kinds.Contains(MediaType.Serie),
            MusicRequestsEnabled = kinds.Contains(MediaType.MusicAlbum)
        });

    // The movies have one right: asking for a movie.
    private void SetMovieRight(bool allowed) =>
        Update(s => s with
        {
            DefaultRequestRights = s.DefaultRequestRights with { Movies = allowed ? [MediaRequestRights.MovieRequest] : [] }
        });

    private void SetProfileRight(bool allowed) =>
        Update(s => s with
        {
            DefaultRequestRights = s.DefaultRequestRights with { Advanced = allowed ? [MediaRequestRights.ProfileChoice] : [] }
        });

    private void SetAutoApprovalRights(IReadOnlyList<string> rights) =>
        Update(s => s with
        {
            DefaultRequestRights = s.DefaultRequestRights with { AutoApproval = MediaRequestRights.Normalize(rights, MediaRequestRights.AutoApproval) }
        });

    // The music rights other than the kinds of release, which have their own choice.
    private IReadOnlyList<string> MusicRequestRights =>
        _settings is null ? [] : MediaRequestRights.Normalize(_settings.DefaultRequestRights.Music, MediaRequestRights.MusicRequests);

    private void SetMusicRights(IReadOnlyList<string> rights) =>
        Update(s => s with
        {
            DefaultRequestRights = s.DefaultRequestRights with
            {
                Music = MediaRequestRights.ReplacePart(s.DefaultRequestRights.Music, MediaRequestRights.MusicRequests, rights, MediaRequestRights.Music)
            }
        });

    // At least one kind stays: forbidding music is the choice above. Every kind is named, so the
    // choice reads back as it was made.
    private void SetMusicKinds(IReadOnlyList<string> kinds)
    {
        if (kinds.Count == 0)
            return;

        Update(s => s with
        {
            DefaultRequestRights = s.DefaultRequestRights with
            {
                Music = MediaRequestRights.ReplacePart(s.DefaultRequestRights.Music, MediaRequestRights.MusicReleaseKindRights, kinds, MediaRequestRights.Music)
            }
        });
    }

    private void SetSerieRights(IReadOnlyList<string> rights) =>
        Update(s => s with
        {
            DefaultRequestRights = s.DefaultRequestRights with { Series = MediaRequestRights.Normalize(rights, MediaRequestRights.Series) }
        });

    /// <summary>The groups of this page share its settings: only leaving the page loses the changes.</summary>
    private bool StaysOnThePage(string targetLocation)
    {
        var path = "/" + Navigation.ToBaseRelativePath(Navigation.ToAbsoluteUri(targetLocation).GetLeftPart(UriPartial.Path)).Trim('/');
        return path.Equals(BasePath, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(BasePath + "/", StringComparison.OrdinalIgnoreCase);
    }

    private async Task OnBeforeNavigationAsync(LocationChangingContext context)
    {
        if (!IsDirty || _saving || StaysOnThePage(context.TargetLocation))
            return;

        var confirmed = await DialogService.ShowMessageBoxAsync(
            S["UnsavedChangesTitle"],
            S["UnsavedChangesMessage"],
            yesText: S["Continue"],
            cancelText: S["Cancel"]);

        if (confirmed is not true)
            context.PreventNavigation();
    }

    private void CancelChanges()
    {
        if (_settings is null)
            return;

        _settings = _formTracker.Restore();
        _libraries = _savedLibraries;
    }

    /// <summary>
    /// The fields of this page, laid over <paramref name="latest"/>: the switches of the
    /// Discover page and the list of services are edited on their own pages, and what was saved
    /// there meanwhile is kept.
    /// </summary>
    public static DiscoverySettingsDto Merge(DiscoverySettingsDto latest, DiscoverySettingsDto edited) =>
        latest with
        {
            RequestsEnabled = edited.RequestsEnabled,
            IssuesEnabled = edited.IssuesEnabled,
            MovieRequestsEnabled = edited.MovieRequestsEnabled,
            SerieRequestsEnabled = edited.SerieRequestsEnabled,
            MusicRequestsEnabled = edited.MusicRequestsEnabled,
            MovieQuotaLimit = edited.MovieQuotaLimit,
            MovieQuotaDays = edited.MovieQuotaDays,
            SerieQuotaLimit = edited.SerieQuotaLimit,
            SerieQuotaDays = edited.SerieQuotaDays,
            MusicQuotaLimit = edited.MusicQuotaLimit,
            MusicQuotaDays = edited.MusicQuotaDays,
            ArtistQuotaLimit = edited.ArtistQuotaLimit,
            ArtistQuotaDays = edited.ArtistQuotaDays,
            MovieApprovalThreshold = edited.MovieApprovalThreshold,
            SerieApprovalThreshold = edited.SerieApprovalThreshold,
            MusicApprovalThreshold = edited.MusicApprovalThreshold,
            DefaultRequestRights = edited.DefaultRequestRights
        };

    private async Task SaveAsync()
    {
        if (_settings is null || _saving || !IsDirty)
            return;

        _saving = true;
        try
        {
            if (_formTracker.IsDirty(_settings))
            {
                var latest = await Discovery.GetDiscoverySettingsAsync();
                var saved = Merge(latest, _settings);
                await Discovery.UpdateDiscoverySettingsAsync(saved);
                _settings = saved;
                _formTracker.Capture(saved);
            }

            var changed = ChangedDestinationTypes;
            foreach (var type in changed)
                await Discovery.UpdateLibraryDestinationsAsync(type, [.. DestinationsOf(_libraries, type)]);
            if (changed.Count > 0)
                _libraries = _savedLibraries = (await Discovery.GetRequestDestinationsAsync()).Libraries;

            Snackbar.Add(L["SaveSuccess"], K7Severity.Success);
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _saving = false;
        }
    }

    private sealed record SectionItem(string Key, string Icon, string TitleKey, string DescriptionKey);
}
