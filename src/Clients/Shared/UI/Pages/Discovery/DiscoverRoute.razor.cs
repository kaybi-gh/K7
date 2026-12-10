using K7.Clients.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Discovery;

public partial class DiscoverRoute : IDisposable
{
    [Inject] private IFeedHubHostService FeedHub { get; set; } = default!;

    [Inject] private NavigationManager Navigation { get; set; } = default!;

    [Parameter] public string? Kind { get; set; }

    [Parameter] public string? ExternalId { get; set; }

    private DiscoverRoutePage Page =>
        Kind is not null && ExternalId is not null
            ? DiscoverRoutePage.Title
            : Navigation.ToBaseRelativePath(Navigation.Uri).Split('?', '#')[0].TrimEnd('/')
                .Equals("discover/browse", StringComparison.OrdinalIgnoreCase)
                ? DiscoverRoutePage.Browse
                : DiscoverRoutePage.Discover;

    // The host turns on after the layout knows the account: the page drawn here meanwhile
    // gives way to the one the host keeps.
    protected override void OnInitialized() => FeedHub.Changed += OnFeedHubChanged;

    private void OnFeedHubChanged() => InvokeAsync(StateHasChanged);

    public void Dispose() => FeedHub.Changed -= OnFeedHubChanged;

    private enum DiscoverRoutePage
    {
        Discover,
        Browse,
        Title
    }
}
