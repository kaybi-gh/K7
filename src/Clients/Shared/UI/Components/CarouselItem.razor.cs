using K7.Clients.Shared.Helpers;
using Microsoft.AspNetCore.Components;

namespace K7.Clients.Shared.UI.Components;

public partial class CarouselItem : IDisposable
{
    [CascadingParameter] private CarouselSlideWindow? SlideWindow { get; set; }

    [Parameter] public RenderFragment? ChildContent { get; set; }
    [Parameter] public string? Class { get; set; }
    [Parameter] public string? ItemId { get; set; }
    [Parameter] public int? Index { get; set; }
    [Parameter] public bool InitialFocus { get; set; }

    private bool _rendered;

    private bool _renderContent => SlideWindow?.ShouldRender(Index) ?? true;

    private string _itemClass =>
        _renderContent
            ? $"carousel-item {Class}"
            : SlideWindow is { Grows: true }
                ? $"carousel-item carousel-item--ahead {Class}"
                : $"carousel-item carousel-item--placeholder {Class}";

    private Dictionary<string, object>? _initialFocusAttributes =>
        InitialFocus ? new Dictionary<string, object> { ["data-initial-focus"] = true } : null;

    protected override void OnInitialized()
    {
        if (SlideWindow is not null)
            SlideWindow.Grown += OnWindowGrown;
    }

    protected override void OnAfterRender(bool firstRender) => _rendered = _renderContent;

    public void Dispose()
    {
        if (SlideWindow is not null)
            SlideWindow.Grown -= OnWindowGrown;
    }

    private void OnWindowGrown()
    {
        if (!_rendered && _renderContent)
            InvokeAsync(StateHasChanged).FireAndForget();
    }
}
