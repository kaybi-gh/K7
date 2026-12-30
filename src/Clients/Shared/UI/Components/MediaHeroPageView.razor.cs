using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The frame of a media page with a hero. It knows nothing of where the title comes from: the
/// page of an artist of the catalog and the pages of the titles the server does not have both
/// fill it, so they look and behave the same and change together.
/// </summary>
public partial class MediaHeroPageView : IAsyncDisposable
{
    private const string FocusTarget =
        "[data-tv-scroll-zone='actions'] [data-initial-focus], [data-tv-scroll-zone='actions'] .focusable";

    private ElementReference _scrollRoot;
    private bool _scrollInitialized;
    private bool _scrollRootShared;
    private bool _initialFocusApplied;

    [Inject] private IK7DialogService DialogService { get; set; } = default!;

    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;

    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;

    /// <summary>The title is being read: the page shows its skeleton.</summary>
    [Parameter] public bool Loading { get; set; }

    /// <summary>Lines of text held while the page loads: 0 when it often has none.</summary>
    [Parameter] public int SkeletonOverviewLines { get; set; } = 4;

    /// <summary>There is no such title: <see cref="MissingContent"/> is shown in place of the page.</summary>
    [Parameter] public bool Missing { get; set; }

    [Parameter] public RenderFragment? MissingContent { get; set; }

    /// <summary>A class of the page, for what it styles itself.</summary>
    [Parameter] public string? Class { get; set; }

    [Parameter] public string? Title { get; set; }

    /// <summary>The picture beside the name, when the appearance settings show one.</summary>
    [Parameter] public string? PosterUrl { get; set; }

    /// <summary>The picture beside the name is a portrait or a cover, not a poster.</summary>
    [Parameter] public bool SquarePoster { get; set; }

    [Parameter] public string? BackdropUrl { get; set; }

    [Parameter] public string? BackdropHighResUrl { get; set; }

    [Parameter] public string? DominantColor { get; set; }

    /// <summary>The line of chips and facts under the name.</summary>
    [Parameter] public RenderFragment? Facts { get; set; }

    /// <summary>One more line under the facts, such as "not on the server".</summary>
    [Parameter] public string? Note { get; set; }

    [Parameter] public string? NoteIcon { get; set; }

    [Parameter] public string? NoteTestId { get; set; }

    [Parameter] public string? Tagline { get; set; }

    /// <summary>The overview or the biography. It is cut short on the page and opens whole in a dialog.</summary>
    [Parameter] public string? Overview { get; set; }

    /// <summary>The tagline and the overview make room for what the page shows in <see cref="AfterActions"/>.</summary>
    [Parameter] public bool TextHidden { get; set; }

    /// <summary>The buttons of the hero. The first one that can take the focus gets it.</summary>
    [Parameter] public RenderFragment? Actions { get; set; }

    /// <summary>Under the buttons, still in the hero.</summary>
    [Parameter] public RenderFragment? AfterActions { get; set; }

    /// <summary>The rows under the hero.</summary>
    [Parameter] public RenderFragment? ChildContent { get; set; }

    [Parameter] public bool HasBelowContent { get; set; }

    private bool HasOverview => !string.IsNullOrWhiteSpace(Overview);

    public async ValueTask DisposeAsync()
    {
        if (_scrollInitialized)
            await TvDetailScrollJs.TryDisposeAsync(JSRuntime, _scrollRoot);

        GC.SuppressFinalize(this);
    }

    protected override void OnParametersSet()
    {
        // The skeleton replaces the page: the element that scrolls will be a new one.
        if (Loading || Missing)
        {
            _scrollInitialized = false;
            _initialFocusApplied = false;
            _scrollRootShared = false;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (Loading || Missing)
            return;

        // The element that scrolls is known once it is rendered: a second render hands it to the
        // backdrop, which darkens as the page scrolls.
        if (!_scrollRootShared)
        {
            _scrollRootShared = true;
            StateHasChanged();
        }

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
                await SpatialNav.FocusFirstAsync(FocusTarget);
            }
            catch (Exception ex) when (ex is InvalidOperationException or JSException or JSDisconnectedException)
            {
            }
        }
    }

    private Task OnOverviewKeyDownAsync(KeyboardEventArgs args) =>
        args.Key is "Enter" or " " ? OpenOverviewDialogAsync() : Task.CompletedTask;

    private Task OpenOverviewDialogAsync()
    {
        if (!HasOverview)
            return Task.CompletedTask;

        var options = new K7DialogOptions { CloseOnEscapeKey = true, MaxWidth = K7DialogMaxWidth.Small, FullWidth = true };
        var parameters = new K7DialogParameters();
        parameters["ContentText"] = Overview;
        parameters["ButtonText"] = S["Cancel"].Value;
        return DialogService.ShowAsync<OverviewDialog>(Title ?? string.Empty, parameters, options);
    }
}
