using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Pages.Discovery;

public partial class ExternalPersonPage : IDisposable
{
    private const string PersonPlaceholderSrc = "_content/K7.Clients.Shared.UI/images/person-placeholder.png";

    private readonly CancellationTokenSource _disposal = new();
    private ExternalPersonDto? _person;
    private ElementReference _scrollRoot;
    private bool _isLoading = true;
    private bool _watchlistEnabled;
    private bool _scrollInitialized;
    private bool _initialFocusApplied;

    [Inject] private IDiscoveryService DiscoveryService { get; set; } = default!;

    [Inject] private IK7DialogService DialogService { get; set; } = default!;

    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;

    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;

    [Parameter] public string ExternalId { get; set; } = "";

    private bool HasBelowContent => _person is { Titles.Count: > 0 };

    // Something of the hero takes the focus: the biography, or the way to the catalog.
    private bool HasHeroActions =>
        _person is not null && (!string.IsNullOrEmpty(_person.Biography) || _person.CatalogPersonId is not null);

    // A person has no picture wide enough: one of their titles sets the mood behind the page.
    private string? BackdropUrl =>
        _person?.Titles.Select(title => title.BackdropUrl).FirstOrDefault(url => !string.IsNullOrEmpty(url))
        ?? _person?.Titles.Select(title => title.PosterUrl).FirstOrDefault(url => !string.IsNullOrEmpty(url));

    protected override async Task OnParametersSetAsync()
    {
        _isLoading = true;
        _person = null;

        // The page is drawn again from its skeleton: the element that scrolls is a new one.
        _scrollInitialized = false;
        _initialFocusApplied = false;

        try
        {
            _watchlistEnabled = (await DiscoveryService.GetDiscoveryAvailabilityAsync(_disposal.Token)).WatchlistEnabled;
            _person = await DiscoveryService.GetExternalPersonAsync(ExternalId, _disposal.Token);
        }
        catch (HttpRequestException)
        {
            _person = null;
        }
        catch (OperationCanceledException)
        {
            return;
        }

        _isLoading = false;
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_isLoading || _person is null)
            return;

        if (HasBelowContent)
        {
            if (!_scrollInitialized)
                _scrollInitialized = await TvDetailScrollJs.TryInitAsync(JSRuntime, _scrollRoot);
            else
                await TvDetailScrollJs.TrySyncAsync(JSRuntime, _scrollRoot);
        }

        if (!_initialFocusApplied)
        {
            _initialFocusApplied = true;
            try
            {
                await SpatialNav.FocusFirstAsync("[data-initial-focus]");
            }
            catch (InvalidOperationException)
            {
            }
        }
    }

    public void Dispose()
    {
        _disposal.Cancel();
        _disposal.Dispose();

        if (_scrollInitialized)
            TvDetailScrollJs.TryDisposeAsync(JSRuntime, _scrollRoot).FireAndForget();
    }

    private static int Age(DateOnly birthday)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var age = today.Year - birthday.Year;
        if (birthday.AddYears(age) > today)
            age--;

        return age;
    }

    private Task OpenBioDialogAsync()
    {
        if (_person is null || string.IsNullOrWhiteSpace(_person.Biography))
            return Task.CompletedTask;

        var options = new K7DialogOptions { CloseOnEscapeKey = true, MaxWidth = K7DialogMaxWidth.Small, FullWidth = true };
        var parameters = new K7DialogParameters();
        parameters["ContentText"] = _person.Biography;
        parameters["ButtonText"] = S["Cancel"].Value;
        return DialogService.ShowAsync<OverviewDialog>(_person.Name, parameters, options);
    }
}
