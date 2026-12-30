using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.CustomNav;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Admin.Dialogs;

/// <summary>
/// The look of a large card of Explore for the whole server: the one of a library group, or the
/// one of Discover when there is no group. Saves on its own.
/// </summary>
public partial class ExploreCardDialog
{
    private const long MaxFileSize = 10 * 1024 * 1024;

    private static readonly CardPageCard _discover = CardPageCatalog.Find(CardPageCards.Discover)!;

    private string? _description;
    private string? _icon;
    private string? _ownColor;
    private ExploreTapAction _tapAction;
    private Guid? _coverId;
    private string? _coverColor;
    private CoverPickerResult? _pendingCover;
    private bool _isSubmitting;

    [Inject] private ILibraryService LibraryService { get; set; } = default!;
    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = null!;

    /// <summary>Null for the card of Discover.</summary>
    [Parameter] public LibraryGroupDto? Group { get; set; }

    [Parameter] public DiscoveryCardDto? DiscoveryCard { get; set; }

    private IReadOnlyList<ButtonGroupOption<ExploreTapAction>> TapActionOptions =>
    [
        new(ExploreTapAction.Suggestions, L["TapActionSuggestions"]),
        new(ExploreTapAction.Browse, L["TapActionBrowse"])
    ];

    private string Title => Group?.Title ?? PageL[_discover.TitleKey];

    private string PreviewDescription => Group is null && string.IsNullOrWhiteSpace(_description)
        ? PageL[_discover.DescriptionKey]
        : _description ?? "";

    private string PreviewIcon => Group is null
        ? _discover.Icon
        : LibraryGroupIcons.For(Group with { Icon = _icon });

    private bool HasOwnCover => _coverId is not null || _pendingCover is not null;

    // A picture picked from the disk shows once it is saved.
    private string? PreviewImageUrl => _pendingCover?.File is not null
        ? null
        : LibraryGroupCardColors.GetCoverUrl(
            _pendingCover?.SourcePictureId ?? _coverId,
            Group is null ? DiscoveryCard?.DefaultPictureId : Group.DefaultCoverPictureId);

    private string? ImageColor => DominantColorCss.ToHexColor(HasOwnCover
        ? _coverColor
        : Group is null ? DiscoveryCard?.DefaultDominantColor : Group.DefaultCoverDominantColor);

    /// <summary>What the card takes when nobody chose a color: a library follows its picture, Discover keeps its own.</summary>
    private string AutomaticColor => Group is null
        ? _discover.Tone
        : ImageColor ?? LibraryGroupCardColors.GetDefaultHex(Group.MediaType);

    /// <summary>True once the card is saved.</summary>
    public static async Task<bool> EditAsync(
        IK7DialogService dialogs,
        string title,
        LibraryGroupDto? group,
        DiscoveryCardDto? discoveryCard)
    {
        var parameters = new K7DialogParameters<ExploreCardDialog>();
        parameters.Add(d => d.Group, group);
        parameters.Add(d => d.DiscoveryCard, discoveryCard);
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Medium, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await dialogs.ShowAsync<ExploreCardDialog>(title, parameters, options);
        return await dialog.Result is { Canceled: false };
    }

    protected override void OnInitialized()
    {
        _description = Group is null ? DiscoveryCard?.Description : Group.Description;
        _icon = Group?.Icon;
        _tapAction = Group?.ExploreTapAction ?? ExploreTapAction.Suggestions;
        _coverId = Group is null ? DiscoveryCard?.PictureId : Group.CoverPictureId;
        _coverColor = Group is null ? DiscoveryCard?.DominantColor : Group.CoverDominantColor;
        var color = Group is null ? DiscoveryCard?.Color : Group.CardColor;
        _ownColor = string.IsNullOrEmpty(color) ? null : color;
    }

    private void ChooseColor(string value) =>
        _ownColor = string.Equals(value, AutomaticColor, StringComparison.OrdinalIgnoreCase) ? null : value;

    private async Task OpenIconPickerAsync()
    {
        var parameters = new K7DialogParameters<K7IconPickerDialog>();
        parameters.Add(x => x.InitialValue, _icon);
        parameters.Add(x => x.SearchPlaceholder, L["IconSearch"].Value);
        parameters.Add(x => x.CancelText, S["Cancel"].Value);
        parameters.Add(x => x.ConfirmText, S["Confirm"].Value);
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<K7IconPickerDialog>(L["IconLabel"].Value, parameters, options);
        var result = await dialog.Result;
        if (result is { Canceled: false })
            _icon = result.Data as string;
    }

    private async Task OpenCoverPickerAsync()
    {
        List<LibraryPictureDto> pictures;
        try
        {
            pictures = await ReadPicturesAsync();
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
            return;
        }

        var parameters = new K7DialogParameters<K7CoverPickerDialog>();
        parameters.Add(x => x.Pictures, pictures);
        parameters.Add(x => x.PreferredType, MetadataPictureType.Backdrop);
        parameters.Add(x => x.CancelText, S["Cancel"].Value);
        parameters.Add(x => x.ConfirmText, S["Confirm"].Value);
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Large, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<K7CoverPickerDialog>(L["CoverLabel"].Value, parameters, options);
        if (await dialog.Result is not { Canceled: false, Data: CoverPickerResult cover })
            return;

        _pendingCover = cover;
        _coverColor = pictures.Find(picture => picture.Id == cover.SourcePictureId)?.DominantColor;
    }

    // Discover belongs to no library: it takes the backdrops of all of them.
    private async Task<List<LibraryPictureDto>> ReadPicturesAsync()
    {
        var libraryIds = Group?.LibraryIds ?? [.. (await LibraryService.GetLibrariesAsync()).Select(library => library.Id)];
        var pictures = new List<LibraryPictureDto>();
        foreach (var libraryId in libraryIds)
            pictures.AddRange(await LibraryService.GetLibraryPicturesAsync(libraryId));

        return
        [
            .. pictures
                .DistinctBy(picture => picture.Id)
                .Where(picture => Group is not null || picture.Type == MetadataPictureType.Backdrop)
        ];
    }

    private void RemoveCover()
    {
        _pendingCover = null;
        _coverId = null;
        _coverColor = null;
    }

    private void Cancel() => Dialog.Cancel();

    private async Task Submit()
    {
        _isSubmitting = true;
        try
        {
            await (Group is null ? SaveDiscoverAsync() : SaveGroupAsync(Group));
            Dialog.Close(K7DialogResult.Ok(true));
        }
        catch (Exception ex)
        {
            Snackbar.Add(string.Format(S["ErrorWithDetails"], ex.Message), K7Severity.Error);
        }
        finally
        {
            _isSubmitting = false;
        }
    }

    private async Task SaveDiscoverAsync()
    {
        var pictureId = _pendingCover?.SourcePictureId ?? _coverId;
        if (_pendingCover?.File is { } file)
        {
            await using var stream = file.OpenReadStream(maxAllowedSize: MaxFileSize);
            pictureId = await DiscoveryService.UploadDiscoveryCardPictureAsync(stream, file.Name);
        }

        await DiscoveryService.UpdateDiscoveryCardAsync(new UpdateDiscoveryCardRequest
        {
            PictureId = pictureId,
            Color = _ownColor,
            Description = _description
        });
    }

    private async Task SaveGroupAsync(LibraryGroupDto group)
    {
        await LibraryService.UpdateLibraryGroupAsync(group.Id, new UpdateLibraryGroupRequest
        {
            Description = _description,
            Icon = _icon,
            CardColor = _ownColor ?? string.Empty,
            ExploreTapAction = _tapAction
        });

        if (_pendingCover?.SourcePictureId is { } sourceId)
        {
            await LibraryService.SetLibraryGroupCoverFromPictureAsync(group.Id, sourceId);
        }
        else if (_pendingCover?.File is { } file)
        {
            await using var stream = file.OpenReadStream(maxAllowedSize: MaxFileSize);
            await LibraryService.UploadLibraryGroupCoverAsync(group.Id, stream, file.Name);
        }
        else if (_coverId is null && group.CoverPictureId is not null)
        {
            await LibraryService.RemoveLibraryGroupCoverAsync(group.Id);
        }
    }
}
