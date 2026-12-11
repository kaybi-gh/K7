using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Dialogs;

/// <summary>
/// Edits the kinds of Discover, the quotas and the rights of one account with the fields of the
/// requests settings of the server. Discover offers only the kinds the server suggests, and
/// keeps what the account had for the others; the requests show only while they are on. The fields open on what applies to the account; on Save, a value equal to the one
/// of the server follows the server, any other becomes a choice of the account. Save closes with
/// the <see cref="UserMediaRequestPolicyDto"/> to keep, Cancel with nothing. Back to the server
/// values puts every field back on the server, to be saved like any other change. Save is on only
/// when the fields differ from what the dialog opened on (<see cref="SettingsFormTracker{T}"/>, as
/// on the settings pages), back to the server only when they differ from the server.
/// </summary>
public partial class AdminUserRequestsDialog
{
    // Same bounds as the server.
    private const int MaxQuotaLimit = 1000;
    private const int MaxQuotaDays = 365;

    private const string DiscoverTab = "discover";
    private const string MoviesTab = "movies";
    private const string SeriesTab = "series";
    private const string MusicTab = "music";
    private const string AdvancedTab = "advanced";

    private readonly Dictionary<string, MediaRequestQuotaDto> _quotas = [];

    // What the dialog opened on, as Save would send it: Save waits for something else.
    private readonly SettingsFormTracker<UserMediaRequestPolicyDto> _tracker = new();
    private string _tab = "";
    private bool _movies;
    private bool _profile;
    private IReadOnlyList<string> _music = [];
    private IReadOnlyList<string> _series = [];
    private IReadOnlyList<string> _auto = [];
    private IReadOnlyList<string> _discover = [];
    private AdminUserMediaRequestsDto? _source;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;

    /// <summary>What the account has now, with the quotas and the rights of the server.</summary>
    [Parameter, EditorRequired] public AdminUserMediaRequestsDto Data { get; set; } = new();

    /// <summary>Discover while the server suggests a kind, the kinds of requests while they are on.</summary>
    private IReadOnlyList<TabOption<string>> Tabs
    {
        get
        {
            var tabs = new List<TabOption<string>>(5);
            if (Data.SuggestedDiscoverRights.Count > 0)
                tabs.Add(new(DiscoverTab, L["KindDiscover"], Phosphor.Compass));
            if (Data.RequestsEnabled)
            {
                tabs.Add(new(MoviesTab, L["KindMovies"], Phosphor.FilmStrip));
                tabs.Add(new(SeriesTab, L["KindSeries"], Phosphor.MonitorPlay));
                tabs.Add(new(MusicTab, L["KindMusic"], Phosphor.MusicNotes));
                tabs.Add(new(AdvancedTab, L["KindAdvanced"], Phosphor.SlidersHorizontal));
            }

            return tabs;
        }
    }

    protected override void OnParametersSet()
    {
        if (ReferenceEquals(_source, Data))
            return;

        // The fields hold their own values: the sheet keeps what was saved until Save.
        _source = Data;
        Show(Data.Policy);
        _tracker.Capture(BuildPolicy());
        if (Tabs.All(tab => tab.Value != _tab))
            _tab = Tabs.Count > 0 ? Tabs[0].Value : "";
    }

    /// <summary>
    /// Fills the fields with what a policy gives the account: its own choices, else those of the
    /// server. An unlimited quota shows the period it was saved with.
    /// </summary>
    private void Show(UserMediaRequestPolicyDto policy)
    {
        foreach (var kind in MediaRequestQuotaKinds.All)
        {
            var own = policy.QuotaOf(kind);
            _quotas[kind] = own.Mode switch
            {
                MediaRequestQuotaMode.Custom => new MediaRequestQuotaDto { Limit = own.Limit, Days = own.Days },
                MediaRequestQuotaMode.Unlimited => new MediaRequestQuotaDto { Limit = 0, Days = own.Days },
                _ => ServerQuota(kind)
            };
        }

        _movies = (policy.MovieRights ?? Data.DefaultRights.Movies).Contains(MediaRequestRights.MovieRequest);
        _music = MediaRequestRights.WithReleaseKinds(policy.MusicRights ?? Data.DefaultRights.Music);
        _series = MediaRequestRights.Normalize(policy.SerieRights ?? Data.DefaultRights.Series, MediaRequestRights.Series);
        _profile = (policy.AdvancedRights ?? Data.DefaultRights.Advanced).Contains(MediaRequestRights.ProfileChoice);
        _auto = MediaRequestRights.Normalize(policy.AutoApprovalRights ?? Data.DefaultRights.AutoApproval, MediaRequestRights.AutoApproval);
        _discover = MediaRequestRights.Normalize(policy.DiscoverRights ?? MediaRequestRights.Discover, MediaRequestRights.Discover);
    }

    /// <summary>The kinds of Discover the account sees, among those the server suggests.</summary>
    private IReadOnlyList<string> SuggestedDiscover => [.. _discover.Where(Data.SuggestedDiscoverRights.Contains)];

    /// <summary>Picks the kinds of Discover among those the server suggests; the others keep what they had.</summary>
    private void SetDiscover(IReadOnlyList<string> picked) =>
        _discover = MediaRequestRights.Normalize(
            [.. _discover.Where(r => !Data.SuggestedDiscoverRights.Contains(r)), .. picked.Where(Data.SuggestedDiscoverRights.Contains)],
            MediaRequestRights.Discover);

    // At least one kind of release stays: forbidding music is the choice of the music rights.
    private void SetMusicKinds(IReadOnlyList<string> kinds)
    {
        if (kinds.Count > 0)
            _music = MediaRequestRights.ReplacePart(_music, MediaRequestRights.MusicReleaseKindRights, kinds, MediaRequestRights.Music);
    }

    private void SetAutoApproval(string right, bool on) =>
        _auto = MediaRequestRights.Normalize(on ? [.. _auto, right] : _auto.Where(r => r != right), MediaRequestRights.AutoApproval);

    /// <summary>What the fields ask for: only what differs from the server is a choice of the account.</summary>
    private UserMediaRequestPolicyDto BuildPolicy()
    {
        var quotas = new Dictionary<string, MediaRequestQuotaOverrideDto>();
        foreach (var kind in MediaRequestQuotaKinds.All)
        {
            var server = ServerQuota(kind);
            var quota = _quotas[kind];
            if (quota.Limit <= 0)
            {
                // No limit: the period counts nothing but is kept, so it reads back as typed.
                if (server.Limit > 0 || quota.Days != server.Days)
                    quotas[kind] = new MediaRequestQuotaOverrideDto { Mode = MediaRequestQuotaMode.Unlimited, Days = quota.Days };
            }
            else if (quota.Limit != server.Limit || quota.Days != server.Days)
            {
                quotas[kind] = new MediaRequestQuotaOverrideDto { Mode = MediaRequestQuotaMode.Custom, Limit = quota.Limit, Days = quota.Days };
            }
        }

        var serverMovies = Data.DefaultRights.Movies.Contains(MediaRequestRights.MovieRequest);
        return new UserMediaRequestPolicyDto
        {
            Quotas = quotas,
            MovieRights = _movies == serverMovies ? null : _movies ? [MediaRequestRights.MovieRequest] : [],
            MusicRights = OwnRights(_music, MediaRequestRights.WithReleaseKinds(Data.DefaultRights.Music), MediaRequestRights.Music),
            SerieRights = OwnRights(_series, Data.DefaultRights.Series, MediaRequestRights.Series),
            AdvancedRights = OwnRights(_profile ? [MediaRequestRights.ProfileChoice] : [], Data.DefaultRights.Advanced, MediaRequestRights.Advanced),
            AutoApprovalRights = OwnRights(_auto, Data.DefaultRights.AutoApproval ?? [], MediaRequestRights.AutoApproval),
            // Every kind is what the server gives: the account then follows what it suggests.
            DiscoverRights = OwnRights(_discover, MediaRequestRights.Discover, MediaRequestRights.Discover)
        };
    }

    private static List<string>? OwnRights(IReadOnlyList<string> picked, IEnumerable<string> server, IReadOnlyList<string> family)
    {
        var rights = MediaRequestRights.Normalize(picked, family);
        return rights.SequenceEqual(MediaRequestRights.Normalize(server, family)) ? null : rights;
    }

    private MediaRequestQuotaDto ServerQuota(string kind) =>
        Data.ServerQuotas.TryGetValue(kind, out var quota) && quota is not null ? quota : new MediaRequestQuotaDto();

    private string LimitLabel(string kind) => kind switch
    {
        MediaRequestQuotaKinds.Serie => L["SerieQuotaLimit"],
        MediaRequestQuotaKinds.Album => L["AlbumQuotaLimit"],
        MediaRequestQuotaKinds.Artist => L["ArtistQuotaLimit"],
        _ => L["MovieQuotaLimit"]
    };

    private string DaysLabel(string kind) => kind switch
    {
        MediaRequestQuotaKinds.Serie => L["SerieQuotaDays"],
        MediaRequestQuotaKinds.Album => L["AlbumQuotaDays"],
        MediaRequestQuotaKinds.Artist => L["ArtistQuotaDays"],
        _ => L["MovieQuotaDays"]
    };

    /// <summary>What the server gives when the account has nothing of its own.</summary>
    private string ServerQuotaLabel(string kind) =>
        ServerQuota(kind) is { Limit: > 0 } quota
            ? string.Format(L["ServerQuota"], quota.Limit, quota.Days)
            : L["ServerQuotaUnlimited"];

    private string DiscoverLabel(string right) => right switch
    {
        MediaRequestRights.SerieDiscover => L["KindSeries"],
        MediaRequestRights.MusicDiscover => L["KindMusic"],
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
        _ => right
    };

    private void ResetToServer() => Show(new UserMediaRequestPolicyDto());

    private void Cancel() => Dialog.Cancel();

    private void Save() => Dialog.Close(K7DialogResult.Ok(BuildPolicy()));
}
