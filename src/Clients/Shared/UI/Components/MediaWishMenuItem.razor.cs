using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// "Add to my wishes" / "Remove from my wishes" for a media of the catalog, in a media menu.
/// The label never changes with the name of the default wish collection.
/// </summary>
public partial class MediaWishMenuItem
{
    private bool? _inWishes;
    private bool _busy;
    private Guid _loadedFor;

    [Inject] private ICollectionService Collections { get; set; } = default!;
    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [Parameter, EditorRequired] public Guid MediaId { get; set; }

    protected override async Task OnParametersSetAsync()
    {
        if (MediaId == Guid.Empty || MediaId == _loadedFor)
            return;

        _loadedFor = MediaId;
        try
        {
            _inWishes = await Collections.IsMediaWishedAsync(MediaId);
        }
        catch (HttpRequestException)
        {
            // Without the state the entry would say the wrong thing: it stays away.
            _inWishes = null;
        }
    }

    private async Task ToggleAsync()
    {
        if (_busy || _inWishes is not { } inWishes)
            return;

        _busy = true;
        try
        {
            if (inWishes)
                await Collections.RemoveMediaWishAsync(MediaId);
            else
                await Collections.AddMediaWishAsync(MediaId);

            _inWishes = !inWishes;
            Snackbar.Add(inWishes ? L["RemovedFromWishes"] : L["AddedToWishes"], K7Severity.Success);
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
        }
        finally
        {
            _busy = false;
        }
    }
}
