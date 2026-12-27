using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// The frame of the page of a person. It knows nothing of where the person comes from: the
/// page of the catalog and the page of a person the server does not have both fill it, so the
/// two look and behave the same and change together.
/// </summary>
public partial class PersonPageView : IAsyncDisposable
{
    private const string PlaceholderSrc = "_content/K7.Clients.Shared.UI/images/person-placeholder.png";

    private MediaPageBackdrop? _backdrop;
    private ElementReference _scrollRoot;
    private bool _scrollInitialized;
    private bool _initialFocusApplied;
    private string? _slideUrl;
    private string? _slideColor;
    private string? _nextSlideUrl;
    private string? _nextSlideColor;

    [Inject] private IK7DialogService DialogService { get; set; } = default!;

    [Inject] private IJSRuntime JSRuntime { get; set; } = default!;

    [Inject] private ISpatialNavService SpatialNav { get; set; } = default!;

    /// <summary>The person is being read: the page shows its skeleton.</summary>
    [Parameter] public bool Loading { get; set; }

    /// <summary>There is no such person: <see cref="MissingContent"/> is shown in place of the page.</summary>
    [Parameter] public bool Missing { get; set; }

    [Parameter] public RenderFragment? MissingContent { get; set; }

    [Parameter] public string? Name { get; set; }

    [Parameter] public string? PictureUrl { get; set; }

    /// <summary>What they do, such as "Actor, director": the line under the name.</summary>
    [Parameter] public string? Occupation { get; set; }

    [Parameter] public DateOnly? Birthday { get; set; }

    [Parameter] public DateOnly? Deathday { get; set; }

    [Parameter] public string? BirthPlace { get; set; }

    [Parameter] public string? Biography { get; set; }

    /// <summary>One more line under the facts, such as "not on the server".</summary>
    [Parameter] public string? Note { get; set; }

    [Parameter] public string? NoteIcon { get; set; }

    [Parameter] public string? NoteTestId { get; set; }

    [Parameter] public string? BackdropUrl { get; set; }

    [Parameter] public string? BackdropHighResUrl { get; set; }

    /// <summary>The main color of the backdrop.</summary>
    [Parameter] public string? DominantColor { get; set; }

    /// <summary>
    /// The main color of <see cref="PictureUrl"/>: the wash of the page where no artwork shows,
    /// on a phone with the faded style or when the person has none.
    /// </summary>
    [Parameter] public string? PictureColor { get; set; }

    /// <summary>Beside the name: the menu of an administrator.</summary>
    [Parameter] public RenderFragment? NameActions { get; set; }

    /// <summary>Under the biography: buttons that take the focus.</summary>
    [Parameter] public RenderFragment? HeroActions { get; set; }

    /// <summary>Whether <see cref="HeroActions"/> holds something to focus.</summary>
    [Parameter] public bool HasHeroActions { get; set; }

    /// <summary>The rows under the hero.</summary>
    [Parameter] public RenderFragment? ChildContent { get; set; }

    [Parameter] public bool HasBelowContent { get; set; }

    private bool HasBiography => !string.IsNullOrWhiteSpace(Biography);

    // The artwork on screen gives the page its color.
    private string? WashColor => (_slideUrl is null ? DominantColor : _slideColor) ?? PictureColor;

    private string PageStyle =>
        DominantColorCss.ToVariableStyle("--media-dominant-color", WashColor)
        + DominantColorCss.ToVariableStyle("--person-portrait-color", PictureColor);

    // Something of the hero takes the focus: the biography, or what the page put under it.
    // Without either the back button does.
    private bool HasHeroFocus => HasBiography || (HasHeroActions && HeroActions is not null);

    /// <summary>
    /// Fades the picture behind the page to another one. The wash takes its color with it, not
    /// before: the picture may still have to load.
    /// </summary>
    public void ApplyBackdrop(string url, string? dominantColor, bool soft = false)
    {
        _nextSlideUrl = url;
        _nextSlideColor = dominantColor;
        _backdrop?.ApplyFocusedImage(url, soft);
    }

    private void OnSlideShown(string url)
    {
        // A later slide was asked for meanwhile: its own turn comes.
        if (url != _nextSlideUrl)
            return;

        _slideUrl = url;
        _slideColor = _nextSlideColor;
    }

    protected override void OnParametersSet()
    {
        // The skeleton replaces the page: the element that scrolls will be a new one.
        if (Loading || Missing)
        {
            _scrollInitialized = false;
            _initialFocusApplied = false;
            _slideUrl = null;
            _slideColor = null;
            _nextSlideUrl = null;
            _nextSlideColor = null;
        }
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (Loading || Missing)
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
            catch (Exception ex) when (ex is InvalidOperationException or JSException or JSDisconnectedException)
            {
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_scrollInitialized)
            await TvDetailScrollJs.TryDisposeAsync(JSRuntime, _scrollRoot);

        GC.SuppressFinalize(this);
    }

    private static int Age(DateOnly birthday)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var age = today.Year - birthday.Year;
        if (birthday.AddYears(age) > today)
            age--;

        return age;
    }

    private Task OnBioKeyDownAsync(KeyboardEventArgs args) =>
        args.Key is "Enter" or " " ? OpenBioDialogAsync() : Task.CompletedTask;

    private Task OpenBioDialogAsync()
    {
        if (!HasBiography)
            return Task.CompletedTask;

        var options = new K7DialogOptions { CloseOnEscapeKey = true, MaxWidth = K7DialogMaxWidth.Small, FullWidth = true };
        var parameters = new K7DialogParameters();
        parameters["ContentText"] = Biography;
        parameters["ButtonText"] = S["Cancel"].Value;
        return DialogService.ShowAsync<OverviewDialog>(Name ?? string.Empty, parameters, options);
    }
}
