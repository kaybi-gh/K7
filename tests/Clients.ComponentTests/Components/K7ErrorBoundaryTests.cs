using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7ErrorBoundaryTests
{
    [Test]
    public void Navigation_ShouldShowTheNextPage_WhenThePreviousOneFailed()
    {
        using var ctx = new BunitContext();
        ctx.Services.AddSingleton(Substitute.For<IClientErrorReporter>());
        var cut = ctx.Render<K7ErrorBoundary>(p => p
            .Add(x => x.ChildContent, _ => throw new InvalidOperationException("broken page"))
            .Add(x => x.ErrorContent, _ => builder => builder.AddMarkupContent(0, "<p class=\"failed\"></p>")));
        cut.WaitForAssertion(() => cut.FindAll(".failed").Should().ContainSingle());

        cut.Render(p => p.Add(x => x.ChildContent, builder => builder.AddMarkupContent(0, "<p class=\"next\"></p>")));
        cut.FindAll(".failed").Should().ContainSingle();
        ctx.Services.GetRequiredService<NavigationManager>().NavigateTo("/elsewhere");

        cut.WaitForAssertion(() => cut.FindAll(".next").Should().ContainSingle());
        cut.FindAll(".failed").Should().BeEmpty();
    }
}
