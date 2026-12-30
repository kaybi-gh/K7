using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Dialogs;

public partial class CreateCollectionDialog
{
    [Inject] private ICollectionService K7ServerService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = default!;

    [Parameter]
    public MediaType? DefaultMediaType { get; set; }

    /// <summary>The kind the dialog opens on.</summary>
    [Parameter]
    public CollectionKind DefaultKind { get; set; } = CollectionKind.Standard;

    /// <summary>The kind cannot be changed: the picker of a title outside the catalog only makes wish collections.</summary>
    [Parameter]
    public bool KindLocked { get; set; }

    private string _title = "";
    private string? _description;
    private MediaType? _mediaType;
    private VisibilityScope _visibilityScope = VisibilityScope.Nobody;
    private CollectionKind _kind;
    private bool _isSubmitting;

    // A wish collection holds titles outside the catalog: only the types a title can have.
    private static readonly MediaType[] _standardTypes =
    [
        MediaType.Movie, MediaType.MusicAlbum, MediaType.MusicTrack, MediaType.MusicArtist,
        MediaType.Serie, MediaType.SerieSeason, MediaType.SerieEpisode
    ];

    private static readonly MediaType[] _wishTypes = [MediaType.Movie, MediaType.MusicAlbum, MediaType.MusicArtist, MediaType.Serie];

    private bool IsWishes => _kind == CollectionKind.Wishes;

    private IEnumerable<MediaType> MediaTypes => IsWishes ? _wishTypes : _standardTypes;

    private IReadOnlyList<ButtonGroupOption<CollectionKind>> KindOptions =>
    [
        new(CollectionKind.Standard, L["KindStandard"]),
        new(CollectionKind.Wishes, L["KindWishes"])
    ];

    protected override void OnInitialized() => _kind = DefaultKind;

    protected override void OnParametersSet()
    {
        if (DefaultMediaType.HasValue)
            _mediaType = DefaultMediaType;
    }

    private void OnKindChanged(CollectionKind kind)
    {
        _kind = kind;
        if (IsWishes && _mediaType is { } type && !_wishTypes.Contains(type))
            _mediaType = null;
    }

    private string MediaTypeLabel(MediaType type) => type switch
    {
        MediaType.Movie => S["MediaTypeMovies"],
        MediaType.MusicAlbum => S["MediaTypeMusicAlbums"],
        MediaType.MusicTrack => S["MediaTypeMusicTracks"],
        MediaType.MusicArtist => S["MediaTypeMusicArtists"],
        MediaType.Serie => S["MediaTypeSeries"],
        MediaType.SerieSeason => S["MediaTypeSerieSeasons"],
        _ => S["MediaTypeSerieEpisodes"]
    };

    private void Cancel() => Dialog.Cancel();

    private async Task SubmitAsync()
    {
        if (string.IsNullOrWhiteSpace(_title)) return;

        _isSubmitting = true;
        try
        {
            var id = await K7ServerService.CreateCollectionAsync(new CreateCollectionRequest
            {
                Title = _title.Trim(),
                Description = string.IsNullOrWhiteSpace(_description) ? null : _description.Trim(),
                // A wish collection is always private.
                VisibilityScope = IsWishes ? VisibilityScope.Nobody : _visibilityScope,
                MediaType = _mediaType,
                Kind = _kind
            });

            Snackbar.Add(L["Created"], K7Severity.Success);
            Dialog.Close(K7DialogResult.Ok(id));
        }
        catch
        {
            Snackbar.Add(L["Error"], K7Severity.Error);
        }
        finally
        {
            _isSubmitting = false;
        }
    }
}
