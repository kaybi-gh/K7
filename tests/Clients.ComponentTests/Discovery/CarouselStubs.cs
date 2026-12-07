using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Pages.MySpace;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;

namespace K7.Clients.ComponentTests.Discovery;

/// <summary>Stands for the carousel: its title, then what it holds.</summary>
internal sealed class CarouselStub : ComponentBase
{
    [Parameter] public string Title { get; set; } = "";

    [Parameter] public RenderFragment? HeaderActions { get; set; }

    [Parameter] public RenderFragment? ChildContent { get; set; }

    [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? Others { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "section");
        builder.AddAttribute(1, "class", "stub-carousel");
        builder.OpenElement(2, "h2");
        builder.AddContent(3, Title);
        builder.CloseElement();
        builder.OpenElement(4, "div");
        builder.AddAttribute(5, "class", "stub-carousel-actions");
        builder.AddContent(6, HeaderActions);
        builder.CloseElement();
        builder.AddContent(7, ChildContent);
        builder.CloseElement();
    }
}

internal sealed class CarouselItemStub : ComponentBase
{
    [Parameter] public RenderFragment? ChildContent { get; set; }

    [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? Others { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, ChildContent);
}

/// <summary>
/// Stands for the media card: a link with the title, the line under it, and the items of its
/// context menu laid out under the card so a test can press them.
/// </summary>
internal sealed class MediaCardStub : ComponentBase
{
    [Parameter] public MediaCardViewModel? Model { get; set; }

    [Parameter] public string? Href { get; set; }

    [Parameter] public bool Selected { get; set; }

    [Parameter] public bool ContextMenuEnabled { get; set; } = true;

    [Parameter] public RenderFragment? ContextMenuContent { get; set; }

    [Parameter(CaptureUnmatchedValues = true)] public Dictionary<string, object>? Others { get; set; }

    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        builder.OpenElement(0, "a");
        builder.AddAttribute(1, "class", Selected ? "stub-card stub-card--selected" : "stub-card");
        builder.AddAttribute(2, "href", Href);
        builder.AddContent(3, Model?.Title);
        builder.CloseElement();

        if (!string.IsNullOrEmpty(Model?.AdditionalInformations))
        {
            builder.OpenElement(4, "span");
            builder.AddAttribute(5, "class", "stub-card-info");
            builder.AddContent(6, Model.AdditionalInformations);
            builder.CloseElement();
        }

        if (ContextMenuEnabled && ContextMenuContent is not null)
        {
            builder.OpenElement(7, "div");
            builder.AddAttribute(8, "class", "stub-menu");
            builder.AddContent(9, ContextMenuContent);
            builder.CloseElement();
        }
    }
}

/// <summary>Stands for the virtual grid, which needs a browser to measure itself: every item, in order.</summary>
internal sealed class VirtualGridStub : K7VirtualGrid<WatchlistBrowseItem>
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (Items is null || ItemTemplate is null)
            return;

        foreach (var item in Items)
        {
            builder.OpenElement(0, "div");
            builder.SetKey(item);
            builder.AddContent(1, ItemTemplate(item));
            builder.CloseElement();
        }
    }
}

/// <summary>
/// Stands for the grid of the Browse view: every title it was given, and a button that says
/// the end of the grid is near, as scrolling does.
/// </summary>
internal sealed class BrowseGridStub : K7VirtualGrid<ExternalTitleDto>
{
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        if (Items is null || ItemTemplate is null)
            return;

        foreach (var item in Items)
        {
            builder.OpenElement(0, "div");
            builder.SetKey(item);
            builder.AddContent(1, ItemTemplate(item));
            builder.CloseElement();
        }

        builder.OpenElement(2, "button");
        builder.AddAttribute(3, "class", "stub-near-end");
        builder.AddAttribute(4, "onclick", EventCallback.Factory.Create(this, () => OnNearEnd.InvokeAsync()));
        builder.CloseElement();
    }
}
