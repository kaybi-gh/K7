using K7.Clients.Shared.Enums;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Mappings;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities.Collections;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Rules;
using K7.Shared.Enums;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Collections;

public partial class CollectionDetailPage
{
    // Server clamps page size to PagingDefaults.MaxPageSize (100).
    private const int PageSize = 100;

    [Parameter] public required string Id { get; set; }

    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IDeviceService DeviceService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private NavigationManager NavigationManager { get; set; } = default!;
    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;
    [Inject] private IUserAdminService UserAdminService { get; set; } = default!;

    private CollectionDto? _collection;
    private List<CollectionBrowseRow> _browseRows = [];
    private List<CollectionBrowseRow> _displayRows = [];
    private IReadOnlyList<string> _headerPreviewUrls = [];
    private string? _rulesDescription;
    private bool _loading = true;
    private bool _loadingItems = true;
    private bool _evaluating;
    private bool _showUnavailable;
    private CancellationTokenSource? _loadCts;
    private bool _canTrackProgress;
    private bool _canExclude;
    private bool _canSetWatchState;
    private bool _isAdmin;
    private BrowseView<CollectionBrowseRow>? _browseView;
    private K7DataTable<CollectionBrowseRow>? _dataTable;
    private string? _activeSortKey = "order";
    private K7SortDirection _activeSortDirection = K7SortDirection.Ascending;
    private CollectionSortOption _selectedSort = CollectionSortOption.Order;

    private string? _backdropUrl;

    [Inject] private ThemeService ThemeService { get; set; } = default!;

    private BrowseViewMode DefaultView => ThemeService.Settings.PageSkin(MediaPageKind.Collection).View switch
    {
        MediaPageView.List => BrowseViewMode.List,
        MediaPageView.Table => BrowseViewMode.Table,
        MediaPageView.Gallery => BrowseViewMode.Gallery,
        _ => BrowseViewMode.Grid
    };

    /// <summary>Only movies and series have wide pictures: a title of another kind would leave a hole.</summary>
    private bool GalleryAvailable =>
        _browseRows.Count > 0 && _browseRows.All(row => row.Media is LiteMovieDto or LiteSerieDto);

    private string? ArtUrl =>
        ApiClient.GetAbsoluteUri(_collection?.CoverPicture?.GetUri(MetadataPictureSize.Small)?.OriginalString)?.AbsoluteUri
            ?? _headerPreviewUrls.FirstOrDefault();

    private string CountText => _collection is null ? "" : $"{_collection.ItemCount} {L["Items"]}";

    private string FactsText => _collection is null ? "" : string.Join(", ", new string?[]
    {
        _collection.IsDynamic ? L["DynamicHeader"].Value : IsWishes ? L["WishesHeader"].Value : null,
        CountText,
        _collection.IsPublic ? L["Public"] : L["Private"],
        _collection.IsDynamic && _collection.LastEvaluatedAt is { } evaluated
            ? string.Format(L["EvaluatedRelative"], FormatRelativeTime(evaluated))
            : null
    }.Where(fact => fact is not null));

    private string TypeLabel(CollectionBrowseRow row) =>
        MediaTypeLabelHelper.Format(row.Media is { } media ? ToBrowseCard(media)?.MediaType.ToString() : row.External?.MediaType.ToString(), S);

    private MediaCardVariant GridCardVariant =>
        _collection?.MediaType is { } mediaType
            ? MediaCardLayout.VariantForBrowseMediaType(mediaType)
            : MediaCardVariant.Poster;

    private float GridAspectRatio => MediaCardLayout.GridAspectRatio(GridCardVariant);

    private int GridItemWidth => MediaCardLayout.GridItemWidth(GridCardVariant);

    private bool EpisodeStills => _collection?.MediaType == MediaType.SerieEpisode;

    private IReadOnlyList<string>? JumpLabels =>
        _selectedSort is CollectionSortOption.TitleAsc or CollectionSortOption.TitleDesc
            ? BrowseAlphabetJump.Labels
            : null;

    private static readonly CollectionSortOption[] SortOptions =
    [
        CollectionSortOption.Order,
        CollectionSortOption.TitleAsc,
        CollectionSortOption.TitleDesc,
        CollectionSortOption.ReleaseDateDesc,
        CollectionSortOption.ReleaseDateAsc
    ];

    /// <summary>
    /// One entry: a media of the catalog, or, in a wish collection, a title of the provider the
    /// server does not have or the account may not open.
    /// </summary>
    internal sealed record CollectionBrowseRow(Guid ItemId, LiteMediaDto? Media, ExternalTitleDto? External, int Index)
    {
        public string Title => Media?.Title ?? External?.Title ?? "";

        public string SortKey => BrowseAlphabetJump.GetSortTitle(Media?.SortTitle, Title);

        public DateOnly? ReleaseDate =>
            Media?.ReleaseDate ?? (External?.ReleaseYear is { } year ? new DateOnly(year, 1, 1) : null);
    }

    private enum CollectionSortOption
    {
        Order,
        TitleAsc,
        TitleDesc,
        ReleaseDateAsc,
        ReleaseDateDesc
    }


    // TV: at most eight columns, as the library browse grid.
    private const int TvMaxColumns = 8;

    private bool _isTv;

    private int? TvMaxColumnCount => _isTv ? TvMaxColumns : null;

    protected override async Task OnParametersSetAsync()
    {
        _isTv = (DeviceService.CachedDeviceType ?? await DeviceService.GetDeviceTypeAsync()) == DeviceType.TV;
        _canTrackProgress = await FeatureAccess.HasCapabilityAsync(Capability.CanResumePlayback);
        (_canExclude, _isAdmin) = await MediaCardExcludeActions.LoadPermissionsAsync(FeatureAccess);
        _canSetWatchState = await WatchStateActions.CanSetWatchStateAsync(FeatureAccess);

        _loading = true;
        _browseRows.Clear();
        _displayRows = [];
        _headerPreviewUrls = [];
        _backdropUrl = null;
        _rulesDescription = null;

        if (!Guid.TryParse(Id, out var id))
        {
            _loading = false;
            return;
        }

        _collection = await K7ServerService.GetCollectionAsync(id);
        _loading = false;

        if (_collection is not null)
        {
            _rulesDescription = _collection.IsDynamic ? BuildRulesDescription(_collection) : null;
            ApplyCollectionDefaultSort();
            await LoadItemsAsync(id);
        }
    }

    private void ApplyCollectionDefaultSort()
    {
        if (_collection is not { IsDynamic: true })
            return;

        _selectedSort = (_collection.OrderBy, _collection.OrderDescending) switch
        {
            (DynamicPlaylistOrderBy.Title, false) => CollectionSortOption.TitleAsc,
            (DynamicPlaylistOrderBy.Title, true) => CollectionSortOption.TitleDesc,
            (DynamicPlaylistOrderBy.Year, false) => CollectionSortOption.ReleaseDateAsc,
            (DynamicPlaylistOrderBy.Year, true) => CollectionSortOption.ReleaseDateDesc,
            _ => CollectionSortOption.Order
        };
        (_activeSortKey, _activeSortDirection) = MapSortOption(_selectedSort);
    }

    private Task LoadItemsAsync(Guid collectionId)
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = new CancellationTokenSource();
        return LoadItemsCoreAsync(collectionId, _loadCts.Token);
    }

    private async Task LoadItemsCoreAsync(Guid collectionId, CancellationToken cancellationToken)
    {
        _loadingItems = true;
        _browseRows = [];
        RebuildDisplayRows();
        StateHasChanged();

        var includeUnavailable = _collection is { IsDynamic: false } && _showUnavailable;
        var pageNumber = 1;
        var index = 0;

        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var page = await K7ServerService.GetCollectionItemsAsync(
                    collectionId,
                    pageNumber: pageNumber,
                    pageSize: PageSize,
                    includeUnavailable: includeUnavailable,
                    cancellationToken: cancellationToken);

                if (page?.Items is null || page.Items.Count == 0)
                    break;

                foreach (var item in page.Items)
                {
                    if (item.Media is null && item.External is null)
                        continue;

                    _browseRows.Add(new CollectionBrowseRow(item.Id, item.Media, item.External, index));
                    index++;
                }

                RebuildDisplayRows();

                if (pageNumber == 1)
                {
                    RefreshHeaderPreviews();
                    _loadingItems = false;
                }

                if (_dataTable is not null)
                    await _dataTable.RefreshAsync();
                if (_browseView is not null)
                    await _browseView.RefreshAsync();
                StateHasChanged();

                if (!page.HasNextPage)
                    break;

                pageNumber++;
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (cancellationToken.IsCancellationRequested)
            return;

        RefreshHeaderPreviews();
        _loadingItems = false;
        if (_dataTable is not null)
            await _dataTable.RefreshAsync();
        if (_browseView is not null)
            await _browseView.RefreshAsync();
        StateHasChanged();
    }

    private void RefreshHeaderPreviews()
    {
        _headerPreviewUrls = _browseRows
            .SelectMany(r => GetItemPreviewUrls(r))
            .Take(4)
            .ToList();

        // Entries the page does not list (unavailable, hidden) still make the cover, as in the list of collections.
        if (_headerPreviewUrls.Count == 0 && _collection is { ItemCount: > 0 })
        {
            _headerPreviewUrls = _collection.PreviewImageUrls
                .Select(url => MediaPictureUrlHelper.ToDisplayUrl(
                    ApiClient, MediaPictureUrlHelper.WithPictureSize(url, nameof(MetadataPictureSize.Small))))
                .OfType<string>()
                .ToList();
        }

        _backdropUrl = _browseRows
            .Select(row => row.Media?.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Backdrop))
            .Select(picture => MetadataPictureDisplayHelper.ResolveAdaptiveBackdropUrls(picture, ApiClient).DisplayUrl)
            .FirstOrDefault(url => url is not null);
    }

    private Task<K7DataTableResult<CollectionBrowseRow>> LoadTableDataAsync(
        K7DataTableState<CollectionBrowseRow> state, CancellationToken cancellationToken)
    {
        if (state.Count <= 0)
            return Task.FromResult(new K7DataTableResult<CollectionBrowseRow>([], 0));

        var items = _displayRows
            .Skip(state.StartIndex)
            .Take(state.Count)
            .ToList();

        return Task.FromResult(new K7DataTableResult<CollectionBrowseRow>(items, _displayRows.Count));
    }

    private void RebuildDisplayRows()
    {
        _displayRows = SortCollectionRows(_browseRows, _activeSortKey, _activeSortDirection);
    }

    private static List<CollectionBrowseRow> SortCollectionRows(
        IReadOnlyList<CollectionBrowseRow> rows,
        string? sortKey,
        K7SortDirection direction)
    {
        var desc = direction is K7SortDirection.Descending;
        IEnumerable<CollectionBrowseRow> query = rows;

        query = sortKey switch
        {
            "title" => desc
                ? query.OrderByDescending(r => r.SortKey)
                : query.OrderBy(r => r.SortKey),
            "releaseDate" => desc
                ? query.OrderByDescending(r => r.ReleaseDate)
                : query.OrderBy(r => r.ReleaseDate),
            _ => desc ? query.OrderByDescending(r => r.Index) : query.OrderBy(r => r.Index)
        };

        return query.ToList();
    }

    private async Task OnSortChanged(CollectionSortOption value)
    {
        if (value == _selectedSort)
            return;

        _selectedSort = value;
        (_activeSortKey, _activeSortDirection) = MapSortOption(value);
        RebuildDisplayRows();

        if (_dataTable is not null)
            await _dataTable.RefreshAsync();
        if (_browseView is not null)
            await _browseView.RefreshAsync();
    }

    private async Task OnTableSortChanged(SortChangedEventArgs args)
    {
        _activeSortKey = args.SortKey;
        _activeSortDirection = args.Direction;
        _selectedSort = MapSortKey(args.SortKey, args.Direction);
        RebuildDisplayRows();

        if (_dataTable is not null)
            await _dataTable.RefreshAsync();
        if (_browseView is not null)
            await _browseView.RefreshAsync();
    }

    private static GlideTileLabel? GetGlideItemLabel(CollectionBrowseRow row) =>
        GlideTileLabel.For(row.Title, row.Media?.SortTitle);

    private Task ScrollTableToAsync(int itemIndex) =>
        _dataTable?.ScrollToItemIndexAsync(itemIndex) ?? Task.CompletedTask;

    private void OnJumpRequested(string label)
    {
        if (_browseView is null || _displayRows.Count == 0)
            return;

        var ascending = _activeSortDirection is K7SortDirection.Ascending;
        var titles = _displayRows
            .Select(r => r.SortKey)
            .ToList();
        var index = BrowseAlphabetJump.FindIndexForLetter(titles, label, ascending);
        _browseView.ScrollToItemIndex(index);
    }

    private static (string Key, K7SortDirection Direction) MapSortOption(CollectionSortOption option) =>
        option switch
        {
            CollectionSortOption.TitleAsc => ("title", K7SortDirection.Ascending),
            CollectionSortOption.TitleDesc => ("title", K7SortDirection.Descending),
            CollectionSortOption.ReleaseDateAsc => ("releaseDate", K7SortDirection.Ascending),
            CollectionSortOption.ReleaseDateDesc => ("releaseDate", K7SortDirection.Descending),
            _ => ("order", K7SortDirection.Ascending)
        };

    private static CollectionSortOption MapSortKey(string? sortKey, K7SortDirection direction) =>
        (sortKey, direction) switch
        {
            ("title", K7SortDirection.Ascending) => CollectionSortOption.TitleAsc,
            ("title", K7SortDirection.Descending) => CollectionSortOption.TitleDesc,
            ("releaseDate", K7SortDirection.Ascending) => CollectionSortOption.ReleaseDateAsc,
            ("releaseDate", K7SortDirection.Descending) => CollectionSortOption.ReleaseDateDesc,
            _ => CollectionSortOption.Order
        };

    private string GetSortLabel(CollectionSortOption option) => option switch
    {
        CollectionSortOption.Order => L["SortOrder"],
        CollectionSortOption.TitleAsc => LibrarySortL["SortTitleAsc"],
        CollectionSortOption.TitleDesc => LibrarySortL["SortTitleDesc"],
        CollectionSortOption.ReleaseDateDesc => LibrarySortL["SortReleaseDateDesc"],
        CollectionSortOption.ReleaseDateAsc => LibrarySortL["SortReleaseDateAsc"],
        _ => option.ToString()
    };

    private void NavigateToBrowseRow(CollectionBrowseRow row)
    {
        if (row.Media is not null)
            NavigateToItem(row.Media);
        else if (row.External is { } title)
            NavigationManager.NavigateTo(ExternalTitleRoutes.Href(title));
    }

    private void OnColumnPickerRequested() =>
        _dataTable?.ToggleColumnPicker();

    private EventCallback GetRemoveCallback(CollectionBrowseRow row) =>
        _collection?.IsDynamic == true
            ? default
            : EventCallback.Factory.Create(this, () => RemoveItemAsync(row));

    private async Task RemoveItemAsync(CollectionBrowseRow row)
    {
        if (_collection is null) return;

        try
        {
            await K7ServerService.RemoveCollectionItemAsync(_collection.Id, row.ItemId);
            _browseRows.Remove(row);
            ReindexBrowseRows();
            RebuildDisplayRows();
            _collection = _collection with { ItemCount = _browseRows.Count };
            RefreshHeaderPreviews();
            if (_dataTable is not null)
                await _dataTable.RefreshAsync();
            if (_browseView is not null)
                await _browseView.RefreshAsync();
        }
        catch
        {
            Snackbar.Add(L["DeleteError"], K7Severity.Error);
        }
    }

    private void ReindexBrowseRows()
    {
        _browseRows = _browseRows
            .Select((row, index) => row with { Index = index })
            .ToList();
    }

    private async Task EvaluateAsync()
    {
        if (_collection is null) return;

        _evaluating = true;
        try
        {
            await K7ServerService.EvaluateCollectionAsync(_collection.Id);
            _collection = await K7ServerService.GetCollectionAsync(_collection.Id);
            if (_collection is not null)
            {
                _rulesDescription = BuildRulesDescription(_collection);
                ApplyCollectionDefaultSort();
                await LoadItemsAsync(_collection.Id);
            }

            Snackbar.Add(L["ReevaluateSuccess"], K7Severity.Success);
        }
        catch
        {
            Snackbar.Add(L["ReevaluateError"], K7Severity.Error);
        }
        finally
        {
            _evaluating = false;
        }
    }

    private Task ToggleShowUnavailableAsync()
    {
        _showUnavailable = !_showUnavailable;
        return Guid.TryParse(Id, out var id) ? LoadItemsAsync(id) : Task.CompletedTask;
    }

    private Task BrowseInLibraryAsync()
    {
        if (_collection is null || _collection.MediaType is not { } mediaType
            || _collection.LibraryGroupId is not { } groupId
            || _collection.RuleFilter is null || _collection.RuleFilter.Items.Count == 0)
            return Task.CompletedTask;

        try
        {
            var url = LibraryGroupBrowseNavigationHelper.BuildBrowseUrl(
                groupId,
                new LibraryGroupBrowseUrlState(
                    MediaType: mediaType,
                    Filter: _collection.RuleFilter));

            NavigationManager.NavigateTo(url);
        }
        catch
        {
            Snackbar.Add(L["BrowseInLibraryUnavailable"], K7Severity.Error);
        }

        return Task.CompletedTask;
    }

    private async Task OpenEditDialog()
    {
        if (_collection is null) return;

        if (_collection.IsDynamic)
        {
            var collectionId = _collection.Id;
            var parameters = new K7DialogParameters<DynamicPlaylistDialog>
            {
                { x => x.ForCollection, true },
                { x => x.CollectionId, collectionId },
                { x => x.InitialLibraryGroupId, _collection.LibraryGroupId },
                { x => x.InitialTitle, _collection.Title },
                { x => x.InitialDescription, _collection.Description },
                { x => x.InitialVisibilityScope, _collection.VisibilityScope },
                { x => x.InitialMediaType, _collection.MediaType ?? MediaType.Movie },
                { x => x.InitialRuleFilter, _collection.RuleFilter },
                { x => x.InitialLimit, _collection.Limit },
                { x => x.InitialOrderBy, _collection.OrderBy },
                { x => x.InitialOrderDescending, _collection.OrderDescending }
            };
            var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Large, FullWidth = true, CloseOnEscapeKey = true };
            var dialog = await DialogService.ShowAsync<DynamicPlaylistDialog>(L["EditDialogTitle"], parameters, options);
            var result = await dialog.Result;
            if (result is { Canceled: false })
            {
                _collection = await K7ServerService.GetCollectionAsync(collectionId);
                if (_collection is not null)
                {
                    _rulesDescription = BuildRulesDescription(_collection);
                    ApplyCollectionDefaultSort();
                    await LoadItemsAsync(collectionId);
                }
            }
            return;
        }

        var editParameters = new K7DialogParameters<EditCollectionDialog>
        {
            { x => x.CollectionId, _collection.Id },
            { x => x.Title, _collection.Title },
            { x => x.Description, _collection.Description },
            { x => x.VisibilityScope, _collection.VisibilityScope },
            { x => x.CoverPictureId, _collection.CoverPicture?.Id },
            { x => x.Kind, _collection.Kind }
        };

        var editOptions = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var editDialog = await DialogService.ShowAsync<EditCollectionDialog>(L["EditDialogTitle"], editParameters, editOptions);
        var editResult = await editDialog.Result;

        if (editResult is { Canceled: false })
        {
            var collectionId = _collection.Id;
            _collection = await K7ServerService.GetCollectionAsync(collectionId);
            _browseRows.Clear();
            if (_collection is not null)
            {
                ApplyCollectionDefaultSort();
                await LoadItemsAsync(collectionId);
            }
        }
    }

    private bool IsWishes => _collection?.Kind == CollectionKind.Wishes;

    private string DisplayTitle => _collection is null ? "" : CollectionDisplay.Title(_collection, S["DefaultWishesTitle"]);

    /// <summary>Makes this wish collection the one the "my wishes" actions use.</summary>
    private async Task SetDefaultAsync()
    {
        if (_collection is null)
            return;

        try
        {
            await K7ServerService.SetDefaultWishCollectionAsync(_collection.Id);
            _collection = _collection with { IsDefault = true, IsHidden = false };
            Snackbar.Add(L["DefaultSet"], K7Severity.Success);
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
        }
    }

    /// <summary>Hides the collection from the lists, or shows it again. The default wish collection cannot be deleted: it is put away instead.</summary>
    private async Task ToggleHiddenAsync()
    {
        if (_collection is null)
            return;

        var hidden = !_collection.IsHidden;
        try
        {
            await K7ServerService.SetCollectionHiddenAsync(_collection.Id, hidden);
            _collection = _collection with { IsHidden = hidden };
            Snackbar.Add(hidden ? L["Hidden"] : L["Shown"], K7Severity.Success);
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
        }
    }

    private async Task ConfirmDelete()
    {
        if (_collection is null) return;

        var result = await DialogService.ShowMessageBoxAsync(
            L["DeleteConfirmTitle"],
            L["DeleteConfirmMessage"],
            yesText: S["Delete"], danger: true, cancelText: S["Cancel"]);

        if (result != true) return;

        try
        {
            await K7ServerService.DeleteCollectionAsync(_collection.Id);
            Snackbar.Add(L["Deleted"], K7Severity.Success);
            NavigationManager.NavigateTo("/my-space/collections");
        }
        catch
        {
            Snackbar.Add(L["DeleteError"], K7Severity.Error);
        }
    }

    private string BuildRulesDescription(CollectionDto collection)
    {
        if (collection.RuleFilter is null)
            return L["NoRules"];

        var items = collection.RuleFilter.Items.OfType<ConditionRuleItemDto>().ToList();
        if (items.Count == 0) return L["NoRules"];

        var condition = collection.RuleFilter.MatchCondition == RuleMatchCondition.All
            ? L["MatchAnd"].Value
            : L["MatchOr"].Value;
        var rules = items.Select(r =>
        {
            var field = RuleFieldLocalization.GetFieldLabel(r.Field, FieldL, FieldL);
            var op = GetOperatorLabel(r.Operator);
            return string.IsNullOrEmpty(r.Value)
                ? $"{field} {op}"
                : string.Format(L["RuleWithValue"], field, op, r.Value);
        });

        var desc = string.Join(condition, rules);
        if (collection.Limit.HasValue)
            desc += string.Format(L["LimitSuffix"], collection.Limit);
        return desc;
    }

    private string GetOperatorLabel(RuleOperator op) => op switch
    {
        RuleOperator.Equals => OpL["OpEquals"],
        RuleOperator.NotEquals => OpL["OpNotEquals"],
        RuleOperator.Contains => OpL["OpContains"],
        RuleOperator.NotContains => OpL["OpNotContains"],
        RuleOperator.GreaterThan => OpL["OpGreaterThan"],
        RuleOperator.LessThan => OpL["OpLessThan"],
        RuleOperator.GreaterThanOrEqual => OpL["OpGreaterThanOrEqual"],
        RuleOperator.LessThanOrEqual => OpL["OpLessThanOrEqual"],
        RuleOperator.BeginsWith => OpL["OpBeginsWith"],
        RuleOperator.EndsWith => OpL["OpEndsWith"],
        RuleOperator.InLast => OpL["OpInLast"],
        RuleOperator.IsEmpty => OpL["OpIsEmpty"],
        RuleOperator.IsNotEmpty => OpL["OpIsNotEmpty"],
        _ => op.ToString()
    };

    private string FormatRelativeTime(DateTimeOffset dateTime)
    {
        var diff = DateTimeOffset.UtcNow - dateTime;
        if (diff.TotalMinutes < 1) return L["RelativeJustNow"];
        if (diff.TotalMinutes < 60) return string.Format(L["RelativeMinutes"], (int)diff.TotalMinutes);
        if (diff.TotalHours < 24) return string.Format(L["RelativeHours"], (int)diff.TotalHours);
        return string.Format(L["RelativeDays"], (int)diff.TotalDays);
    }

    private void OnItemWatchStateChanged(MediaCardViewModel vm)
    {
        if (!Guid.TryParse(vm.Id, out var mediaId))
            return;

        var state = new UserMediaStateDto
        {
            IsCompleted = vm.Watched,
            ProgressPercentage = vm.Progress
        };

        _browseRows = _browseRows
            .Select(row => row.Media is not null && row.Media.Id == mediaId
                ? row with { Media = row.Media with { UserState = state } }
                : row)
            .ToList();
        RebuildDisplayRows();
    }

    private MediaCardViewModel? ToBrowseCard(LiteMediaDto media) =>
        media.ToCardViewModel(
            ApiClient,
            n => string.Format(S["SeasonNumber"], n),
            episodeStillOnly: EpisodeStills);

    private static string GetItemHref(MediaCardViewModel item) => item.Kind switch
    {
        MediaCardKind.Serie => $"/series/{item.Id}",
        MediaCardKind.Season when item.ParentId is not null && item.SeasonNumber is not null =>
            $"/series/{item.ParentId}/seasons/{item.SeasonNumber}",
        MediaCardKind.Episode when item.ParentId is not null && item.SeasonNumber is not null && item.EpisodeNumber is not null =>
            $"/series/{item.ParentId}/seasons/{item.SeasonNumber}/episodes/{item.EpisodeNumber}",
        MediaCardKind.Cover when item.MediaType == MediaType.MusicArtist => $"/music/artists/{item.Id}",
        MediaCardKind.Cover when item.MediaType == MediaType.MusicTrack && item.ParentId is not null =>
            $"/music/albums/{item.ParentId}#track-{item.Id}",
        MediaCardKind.Cover => $"/music/albums/{item.Id}",
        _ => $"/movies/{item.Id}"
    };

    private static string GetLiteItemHref(LiteMediaDto item) => item switch
    {
        LiteMusicArtistDto artist => $"/music/artists/{artist.Id}",
        LiteMusicAlbumDto album => $"/music/albums/{album.Id}",
        LiteMusicTrackDto track => $"/music/albums/{track.AlbumId}#track-{track.Id}",
        LiteSerieDto serie => $"/series/{serie.Id}",
        LiteSerieSeasonDto season => $"/series/{season.SerieId}/seasons/{season.SeasonNumber}",
        LiteSerieEpisodeDto episode => $"/series/{episode.SerieId}/seasons/{episode.SeasonNumber}/episodes/{episode.EpisodeNumber}",
        _ => $"/movies/{item.Id}"
    };

    private void NavigateToItem(LiteMediaDto item) =>
        NavigationManager.NavigateTo(GetLiteItemHref(item));

    private static MediaCardVariant GetVariant(MediaCardViewModel item) => item.Kind switch
    {
        MediaCardKind.Cover => MediaCardVariant.Cover,
        MediaCardKind.Episode => MediaCardVariant.Backdrop,
        _ => MediaCardVariant.Poster
    };

    private IReadOnlyList<string> GetItemPreviewUrls(CollectionBrowseRow row) =>
        row.Media is not null ? GetItemPreviewUrls(row.Media)
        : row.External?.PosterUrl is { Length: > 0 } posterUrl ? [posterUrl]
        : [];

    private IReadOnlyList<string> GetItemPreviewUrls(LiteMediaDto item)
    {
        var picture = item is LiteSerieEpisodeDto
            ? item.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Still)
            : item.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Cover)
                ?? item.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Poster)
                ?? item.Pictures?.FirstOrDefault(p => p.Type == MetadataPictureType.Still)
                ?? item.Pictures?.FirstOrDefault();

        var url = ApiClient.GetAbsoluteUri(picture?.GetUri(MetadataPictureSize.Small)?.OriginalString)?.AbsoluteUri;
        return url is null ? [] : [url];
    }

    private async Task ExcludeForSelf(MediaCardViewModel item)
    {
        if (await MediaCardExcludeActions.ExcludeForSelfAsync(item, UserAdminService, Snackbar, S))
        {
            _browseRows.RemoveAll(r => r.Media is not null && (r.Media.Id.ToString() == item.Id || r.Media.Id.ToString() == item.ParentId));
            ReindexBrowseRows();
            RebuildDisplayRows();
            RefreshHeaderPreviews();
            if (_dataTable is not null)
                await _dataTable.RefreshAsync();
            if (_browseView is not null)
                await _browseView.RefreshAsync();
        }
    }
}
