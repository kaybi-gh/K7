using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services.Diagnostics;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Components.Discovery;

public partial class ExternalTitleCard
{
    private MediaCardViewModel _model = default!;
    private RenderFragment _menu = default!;
    private string _href = "";
    private string? _placeholderIcon;
    private bool _isMusic;
    private bool _inWishes;
    private bool _wishesBusy;
    private bool? _inWishesParameter;
    private ExternalTitleRequestAction _requestAction;
    private ExternalTitleRequestAction? _requestActionParameter;
    private MediaRequestStatus? _requestStatus;
    private bool _requestedByYou;
    private bool _requestBusy;

    [Inject] private ICollectionService Collections { get; set; } = default!;

    [Inject] private IK7DialogService DialogService { get; set; } = default!;

    [Inject] private IK7Snackbar Snackbar { get; set; } = default!;

    [Inject] private NavigationManager Navigation { get; set; } = default!;

    // The request flow needs the discovery service, which only the cards of Discover use: it is
    // read when the menu asks, so a card elsewhere needs nothing more.
    [Inject] private IServiceProvider Services { get; set; } = default!;

    [Parameter, EditorRequired] public MediaType MediaType { get; set; }

    [Parameter, EditorRequired] public string ExternalId { get; set; } = "";

    [Parameter, EditorRequired] public string Title { get; set; } = "";

    [Parameter] public int? ReleaseYear { get; set; }

    /// <summary>Line under the title, in place of the release year.</summary>
    [Parameter] public string? Subtitle { get; set; }

    [Parameter] public string? PosterUrl { get; set; }

    /// <summary>Set when the server has the title and the account may open it: the card then leads there.</summary>
    [Parameter] public Guid? CatalogMediaId { get; set; }

    /// <summary>A movie the server has as a special of a series: the card opens that special.</summary>
    [Parameter] public CatalogSpecialDto? CatalogSpecial { get; set; }

    /// <summary>The title is in the default wish collection of the account.</summary>
    [Parameter] public bool InWishes { get; set; }

    [Parameter] public MediaRequestStatus? RequestStatus { get; set; }

    /// <summary>The download service already watches for the title on its own.</summary>
    [Parameter] public bool InService { get; set; }

    /// <summary>The account is one of the accounts waiting for the open request of the title.</summary>
    [Parameter] public bool RequestedByYou { get; set; }

    /// <summary>
    /// What the menu offers about a request, as the server decided it in the list: nothing, ask
    /// for it, add the voice of the account, a quota used up, or where the title stands.
    /// </summary>
    [Parameter] public ExternalTitleRequestAction RequestAction { get; set; }

    /// <summary>With <see cref="ExternalTitleRequestAction.Join"/>, the request to join; null sends to the page of the title.</summary>
    [Parameter] public Guid? JoinableRequestId { get; set; }

    /// <summary>Raised after the menu asked for the title or joined its request.</summary>
    [Parameter] public EventCallback OnRequestChanged { get; set; }

    /// <summary>
    /// Offers, in the context menu, to keep the title in the default wish collection or to take
    /// it out, and to add it to another wish collection.
    /// </summary>
    [Parameter] public bool WishesMenuEnabled { get; set; }

    /// <summary>Raised after the menu changed the default wish collection, with the new state of the title.</summary>
    [Parameter] public EventCallback<bool> OnWishesChanged { get; set; }

    /// <summary>More items for the context menu, after the ones of the card.</summary>
    [Parameter] public RenderFragment? MenuContent { get; set; }

    [Parameter] public bool ContextMenuEnabled { get; set; } = true;

    /// <summary>Where every card is in the wishes, the badge says nothing.</summary>
    [Parameter] public bool WishesBadgeHidden { get; set; }

    /// <summary>Where the card stands: it decides what the badge tells.</summary>
    [Parameter] public ExternalTitleCardPlacement Placement { get; set; }

    /// <summary>
    /// Where the account stands with the copy of the server: the card then shows its progress
    /// and whether it was watched, like the cards of the library.
    /// </summary>
    [Parameter] public UserMediaStateDto? UserState { get; set; }

    /// <summary>The card no longer leads to the page: something around it takes the click (selection).</summary>
    [Parameter] public bool LinkDisabled { get; set; }

    [Parameter] public bool Selected { get; set; }

    private bool MenuShown => ContextMenuEnabled && !LinkDisabled;

    protected override void OnInitialized() => _menu = MenuItems;

    protected override void OnParametersSet()
    {
        // The menu changes the state on its own; the parameter wins again when the parent changes it.
        if (_inWishesParameter != InWishes)
        {
            _inWishesParameter = InWishes;
            _inWishes = InWishes;
        }

        // Same as the wishes: what the menu did stands until the parent says otherwise.
        if (_requestActionParameter != RequestAction)
        {
            _requestActionParameter = RequestAction;
            _requestAction = RequestAction;
            _requestStatus = RequestStatus;
            _requestedByYou = RequestedByYou;
        }

        // Music shows as a square cover, with its own picture when it has none.
        _isMusic = ExternalTitleRoutes.IsMusic(MediaType);
        _placeholderIcon = MediaType switch
        {
            MediaType.MusicArtist => Phosphor.MicrophoneStage,
            MediaType.MusicAlbum => Phosphor.VinylRecord,
            _ => null
        };
        _href = ExternalTitleRoutes.Href(MediaType, ExternalId, CatalogMediaId, CatalogSpecial);
        _model = new MediaCardViewModel
        {
            Id = $"{ExternalTitleRoutes.ToKind(MediaType)}-{ExternalId}",
            Title = Title,
            PictureUrl = PosterUrl,
            MediaType = MediaType,
            AdditionalInformations = Subtitle ?? ReleaseYear?.ToString(),
            Watched = UserState?.IsCompleted ?? false,
            Progress = UserState?.ProgressPercentage ?? 0
        };
    }

    private void Open() => Navigation.NavigateTo(_href);

    // Where the title stands, in place of the request entry.
    private string StateKey =>
        InService || _requestStatus == MediaRequestStatus.Approved ? "StateAccepted"
        : _requestStatus == MediaRequestStatus.Pending ? (_requestedByYou ? "StateRequestedByYou" : "StatePending")
        : _requestStatus == MediaRequestStatus.Failed ? "StateFailed"
        : CatalogMediaId is not null || _requestStatus == MediaRequestStatus.Available ? "OnServer"
        : "StateRequested";

    private string StateIcon => StateKey switch
    {
        "OnServer" => "check-circle",
        "StateFailed" => "warning-circle",
        "StateAccepted" => "check",
        _ => "hourglass"
    };

    private MediaRequestFlow CreateRequestFlow() => new(
        Services.GetRequiredService<IDiscoveryService>(),
        DialogService,
        Snackbar,
        Services.GetRequiredService<IStringLocalizer<MediaRequestFlow>>(),
        Services.GetService<IClientDiagnosticLog>());

    /// <summary>
    /// Reads the title, then asks for it the way its page does: at once when there is nothing to
    /// choose, otherwise through the request dialog.
    /// </summary>
    private Task RequestAsync() => RunRequestAsync(async (discovery, flow) =>
    {
        var details = await discovery.GetExternalTitleAsync(MediaType, ExternalId);
        if (details is null)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
            return false;
        }

        return await flow.RequestAsync(details);
    });

    // A series with several requests to join chooses its seasons on its page.
    private Task JoinAsync()
    {
        if (JoinableRequestId is not { } requestId)
        {
            Open();
            return Task.CompletedTask;
        }

        return RunRequestAsync((_, flow) => flow.JoinAsync(requestId));
    }

    private async Task RunRequestAsync(Func<IDiscoveryService, MediaRequestFlow, Task<bool>> run)
    {
        if (_requestBusy)
            return;

        _requestBusy = true;
        try
        {
            var discovery = Services.GetRequiredService<IDiscoveryService>();
            if (!await run(discovery, CreateRequestFlow()))
                return;

            // The answer changed where the title stands: the menu shows it from now on.
            if (await discovery.GetExternalTitleAsync(MediaType, ExternalId) is { } updated)
            {
                _requestAction = updated.RequestAction;
                _requestStatus = updated.RequestStatus;
                _requestedByYou = updated.RequestedByYou;
            }

            StateHasChanged();
            await OnRequestChanged.InvokeAsync();
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
        }
        finally
        {
            _requestBusy = false;
        }
    }

    private async Task ToggleWishAsync()
    {
        // A second click while the first one is on its way would add then remove the title.
        if (_wishesBusy)
            return;

        _wishesBusy = true;
        var add = !_inWishes;
        try
        {
            if (add)
                await Collections.AddWishAsync(MediaType, ExternalId);
            else
                await Collections.RemoveWishAsync(MediaType, ExternalId);
        }
        catch (HttpRequestException)
        {
            Snackbar.Add(L["ActionFailed"], K7Severity.Error);
            return;
        }
        finally
        {
            _wishesBusy = false;
        }

        _inWishes = add;
        Snackbar.Add(add ? L["AddedToWishes"] : L["RemovedFromWishes"], K7Severity.Success);
        StateHasChanged();
        await OnWishesChanged.InvokeAsync(add);
    }

    /// <summary>Opens the picker of the wish collections, which can also make a new one.</summary>
    private async Task AddToCollectionAsync()
    {
        var parameters = new K7DialogParameters<AddToCollectionDialog>
        {
            { x => x.MediaType, MediaType },
            { x => x.ExternalId, ExternalId }
        };
        var options = new K7DialogOptions { MaxWidth = K7DialogMaxWidth.ExtraSmall, FullWidth = true, CloseOnEscapeKey = true };
        await DialogService.ShowAsync<AddToCollectionDialog>(L["AddToCollectionTitle"], parameters, options);
    }
}
