using K7.Clients.Shared.Services;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Pages.Discovery;

public partial class ExternalPersonPage : IDisposable
{
    private readonly CancellationTokenSource _disposal = new();
    private ExternalPersonDto? _person;
    private bool _isLoading = true;
    private bool _wishesEnabled;
    private int _loadVersion;

    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;

    [Inject] private IFeatureAccessService FeatureAccess { get; set; } = default!;

    [Parameter] public string ExternalId { get; set; } = "";

    private bool HasBelowContent => _person is { Titles.Count: > 0 };

    // A person has no picture wide enough: one of their titles sets the mood behind the page.
    private string? BackdropUrl =>
        _person?.Titles.Select(title => title.BackdropUrl).FirstOrDefault(url => !string.IsNullOrEmpty(url))
        ?? _person?.Titles.Select(title => title.PosterUrl).FirstOrDefault(url => !string.IsNullOrEmpty(url));

    protected override async Task OnParametersSetAsync()
    {
        _isLoading = true;
        _person = null;

        // Another person may be asked for before this one answers: only the latest is shown.
        var version = ++_loadVersion;
        ExternalPersonDto? person = null;
        try
        {
            // Wishes are a kind of collection: the menu of a card follows the right to keep collections.
            _wishesEnabled = await FeatureAccess.HasCapabilityAsync(Capability.CanCreatePlaylist);
            person = await DiscoveryService.GetExternalPersonAsync(ExternalId, _disposal.Token);
        }
        catch (HttpRequestException)
        {
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (version != _loadVersion)
            return;

        _person = person;
        _isLoading = false;
    }

    public void Dispose()
    {
        _disposal.Cancel();
        _disposal.Dispose();
    }
}
