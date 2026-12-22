using K7.Clients.Shared.UI.Helpers;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;

namespace K7.Clients.Shared.UI.Components;

/// <summary>
/// Shell of the Visible media settings: one index shared by the libraries of the account and the
/// titles it hid. Each page renders its own content as <see cref="ChildContent"/>.
/// </summary>
public partial class VisibleContentSplit : IDisposable
{
    public const string BasePath = "/settings/content";
    public const string LibrariesPath = BasePath + "/libraries";
    public const string HiddenPath = BasePath + "/hidden";

    /// <summary>Address of the sub-page being rendered.</summary>
    [Parameter, EditorRequired] public string Section { get; set; } = LibrariesPath;

    [Parameter] public RenderFragment? ChildContent { get; set; }

    [Inject] private NavigationManager Navigation { get; set; } = default!;

    private string ActiveTitle => Section == HiddenPath ? L["Hidden"] : L["Libraries"];

    /// <summary>False on the bare index address, which shows the index alone on narrow screens and TV.</summary>
    private bool DetailOpen =>
        !string.Equals(CustomNavPath.From(Navigation), BasePath, StringComparison.OrdinalIgnoreCase);

    public void Dispose() => Navigation.LocationChanged -= OnLocationChanged;

    protected override void OnInitialized() => Navigation.LocationChanged += OnLocationChanged;

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) => InvokeAsync(StateHasChanged);
}
