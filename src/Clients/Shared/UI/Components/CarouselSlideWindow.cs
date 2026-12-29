using K7.Clients.Shared.UI.Helpers;

namespace K7.Clients.Shared.UI.Components;

public sealed class CarouselSlideWindow
{
    public bool Enabled { get; set; }
    public int First { get; set; }
    public int Last { get; set; } = CarouselVirtualWindow.DefaultInitialVisibleCount - 1;

    /// <summary>
    /// The window only gets longer: a card that was reached stays. Cards further on keep their room
    /// (<c>carousel-item--ahead</c>), so nothing moves when they are filled.
    /// </summary>
    public bool Grows { get; private set; }

    /// <summary>The window reached further: the cards it now holds render, the others are left alone.</summary>
    public event Action? Grown;

    public void StartGrowing()
    {
        if (Grows)
            return;

        (Grows, Enabled) = (true, true);
        (First, Last) = (0, CarouselVirtualWindow.GrowingInitialCount - 1);
    }

    /// <summary>The row stopped sliding (it became a grid): everything shows.</summary>
    public void StopGrowing()
    {
        if (!Grows)
            return;

        (Grows, Enabled) = (false, false);
        Grown?.Invoke();
    }

    public void GrowTo(int lastVisible)
    {
        var last = CarouselVirtualWindow.GrowLast(Last, lastVisible);
        if (!Grows || last == Last)
            return;

        Last = last;
        Grown?.Invoke();
    }

    public bool ShouldRender(int? index) =>
        !Enabled || index is null || CarouselVirtualWindow.Contains(First, Last, index.Value);
}
