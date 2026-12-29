using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;
using K7.Shared.Enums;
using K7.Shared.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class CarouselGrowingTests
{
    private const int CardCount = 40;

    private static (BunitContext Ctx, ThemeService Theme) CreateContext(DeviceType device, AppearancePreferencesDto? preferences = null)
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLocalization();
        var theme = new ThemeService();
        theme.Apply(preferences ?? new AppearancePreferencesDto(), device);
        ctx.Services.AddSingleton(theme);
        return (ctx, theme);
    }

    private static RenderFragment Row(bool withIndex = true) => builder =>
    {
        builder.OpenComponent<Carousel>(0);
        builder.AddAttribute(1, nameof(Carousel.ChildContent), (RenderFragment)(cards =>
        {
            for (var i = 0; i < CardCount; i++)
            {
                var number = i;
                cards.OpenComponent<CarouselItem>(0);
                cards.SetKey(number);
                if (withIndex)
                    cards.AddAttribute(1, nameof(CarouselItem.Index), (int?)number);
                cards.AddAttribute(2, nameof(CarouselItem.ChildContent), (RenderFragment)(card => card.AddMarkupContent(0, "<i class=\"card\"></i>")));
                cards.CloseComponent();
            }
        }));
        builder.CloseComponent();
    };

    [Test]
    public void Render_ShouldKeepRoomForTheCardsAhead_WhenOnTv()
    {
        var (ctx, _) = CreateContext(DeviceType.TV);
        using var _ctx = ctx;

        var cut = ctx.Render<MediaSections>(p => p.Add(x => x.ChildContent, Row()));

        cut.FindAll(".card").Should().HaveCount(12);
        cut.FindAll(".carousel-item--ahead").Should().HaveCount(CardCount - 12);
    }

    [Test]
    public async Task OnVisibleSlides_ShouldFillFurtherAndKeepWhatWasFilled_WhenTheEndComesClose()
    {
        var (ctx, _) = CreateContext(DeviceType.TV);
        using var _ctx = ctx;
        var cut = ctx.Render<MediaSections>(p => p.Add(x => x.ChildContent, Row()));
        var carousel = cut.FindComponent<Carousel>();

        await cut.InvokeAsync(() => carousel.Instance.OnVisibleSlides(0, 9));
        cut.FindAll(".card").Should().HaveCount(12);

        await cut.InvokeAsync(() => carousel.Instance.OnVisibleSlides(3, 12));
        cut.WaitForAssertion(() => cut.FindAll(".card").Should().HaveCount(21));

        await cut.InvokeAsync(() => carousel.Instance.OnVisibleSlides(0, 9));
        cut.FindAll(".card").Should().HaveCount(21);

        await cut.InvokeAsync(() => carousel.Instance.OnVisibleSlides(33, CardCount - 1));
        cut.WaitForAssertion(() => cut.FindAll(".card").Should().HaveCount(CardCount));
        cut.FindAll(".carousel-item--ahead").Should().BeEmpty();
    }

    [Test]
    public void Render_ShouldFillEveryCard_WhenNotOnTvOrWithoutIndexOrAsAGrid()
    {
        var (desktop, _) = CreateContext(DeviceType.Desktop);
        using var _desktop = desktop;
        desktop.Render<MediaSections>(p => p.Add(x => x.ChildContent, Row())).FindAll(".card").Should().HaveCount(CardCount);

        var (tv, _) = CreateContext(DeviceType.TV);
        using var _tv = tv;
        tv.Render<MediaSections>(p => p.Add(x => x.ChildContent, Row(withIndex: false))).FindAll(".card").Should().HaveCount(CardCount);
        tv.Render<MediaSections>(p => p.Add(x => x.Lists, true).Add(x => x.ChildContent, Row())).FindAll(".card").Should().HaveCount(CardCount);
    }

    [Test]
    public void Render_ShouldFillEveryCard_WhenTheRowBecomesAGrid()
    {
        var (ctx, _) = CreateContext(DeviceType.TV);
        using var _ctx = ctx;
        var cut = ctx.Render<MediaSections>(p => p.Add(x => x.Lists, false).Add(x => x.ChildContent, Row()));
        cut.FindAll(".card").Should().HaveCount(12);

        cut.Render(p => p.Add(x => x.Lists, true).Add(x => x.ChildContent, Row()));

        cut.WaitForAssertion(() => cut.FindAll(".card").Should().HaveCount(CardCount));
    }
}
