using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Collections;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components.Dialogs;

public partial class AddToCollectionDialog
{
    [Inject] private ICollectionService K7ServerService { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;
    [Inject] private IK7DialogService DialogService { get; set; } = default!;

    [CascadingParameter] private IK7DialogInstance Dialog { get; set; } = default!;

    [Parameter]
    public Guid MediaId { get; set; }

    [Parameter]
    public MediaType? MediaType { get; set; }

    /// <summary>
    /// A title of the provider in place of a media of the catalog (with <see cref="MediaType"/>):
    /// only wish collections can hold it, so only they are offered.
    /// </summary>
    [Parameter]
    public string? ExternalId { get; set; }

    private bool IsTitle => !string.IsNullOrEmpty(ExternalId);

    private List<LiteCollectionDto> _collections = [];
    private bool _loading = true;

    protected override async Task OnInitializedAsync()
    {
        await LoadCollectionsAsync();
    }

    private async Task LoadCollectionsAsync()
    {
        _loading = true;
        // A wish collection may be restricted to one type: a title outside the catalog goes to
        // those of its type and to those that take every type.
        var result = IsTitle
            ? await K7ServerService.GetCollectionsAsync(1, 100, kind: CollectionKind.Wishes)
            : await K7ServerService.GetCollectionsAsync(1, 100, MediaType);
        _collections = result?.Items?
            .Where(c => !c.IsDynamic)
            .Where(c => !IsTitle || c.MediaType is null || c.MediaType == MediaType)
            .OrderByDescending(c => c.IsDefault)
            .ToList() ?? [];
        _loading = false;
    }

    private async Task SelectCollection(LiteCollectionDto collection)
    {
        try
        {
            await AddAsync(collection.Id);
            Snackbar.Add(string.Format(L["AddedToCollection"], DisplayTitle(collection)), K7Severity.Success);
            Dialog.Close(K7DialogResult.Ok(collection.Id));
        }
        catch
        {
            Snackbar.Add(L["AddError"], K7Severity.Error);
        }
    }

    private async Task CreateNewCollection()
    {
        var parameters = new K7DialogParameters<CreateCollectionDialog>
        {
            { x => x.DefaultMediaType, IsTitle ? null : MediaType },
            { x => x.DefaultKind, IsTitle ? CollectionKind.Wishes : CollectionKind.Standard },
            { x => x.KindLocked, IsTitle }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.Small, FullWidth = true, CloseOnEscapeKey = true };
        var dialog = await DialogService.ShowAsync<CreateCollectionDialog>(L["NewCollectionTitle"], parameters, options);
        var result = await dialog.Result;

        if (result is { Canceled: false, Data: Guid newId })
        {
            try
            {
                await AddAsync(newId);
                Snackbar.Add(L["AddedToNewCollection"], K7Severity.Success);
                Dialog.Close(K7DialogResult.Ok(newId));
            }
            catch
            {
                Snackbar.Add(L["CreatedButAddFailed"], K7Severity.Warning);
                Dialog.Close(K7DialogResult.Ok(newId));
            }
        }
        else
        {
            await LoadCollectionsAsync();
        }
    }

    private Task AddAsync(Guid collectionId) =>
        IsTitle && MediaType is { } mediaType
            ? K7ServerService.AddCollectionTitleAsync(collectionId, mediaType, ExternalId!)
            : K7ServerService.AddCollectionItemAsync(collectionId, MediaId);

    private string DisplayTitle(LiteCollectionDto collection) => CollectionDisplay.Title(collection, S["DefaultWishesTitle"]);

    private void Cancel() => Dialog.Cancel();
}
