using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.MySpace;

/// <summary>Leads to the default wish collection of the account, made by the server the first time it is asked for.</summary>
public partial class MySpaceWishesRedirect
{
    public const string LegacyWatchlistPath = "/my-space/watchlist";

    public const string WishesPath = "/my-space/wishes";

    [Inject] private ICollectionService Collections { get; set; } = default!;
    [Inject] private NavigationManager Navigation { get; set; } = default!;

    protected override async Task OnInitializedAsync()
    {
        string target;
        try
        {
            var wishes = await Collections.GetWishesAsync();
            target = wishes is null ? "/my-space/collections" : $"/collections/{wishes.CollectionId}";
        }
        catch (HttpRequestException)
        {
            // The collections page still lists the wish collections.
            target = "/my-space/collections";
        }

        Navigation.NavigateTo(target, replace: true);
    }
}
