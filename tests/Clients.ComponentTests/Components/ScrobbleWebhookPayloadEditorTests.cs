using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class ScrobbleWebhookPayloadEditorTests
{
    [Test]
    public void Events_ShouldBeRemoved_WhenStoredWithAnotherCase()
    {
        using var ctx = new BunitContext();
        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        HashSet<string>? changed = null;

        var cut = ctx.Render<ScrobbleWebhookPayloadEditor>(p => p
            .Add(x => x.EnabledEvents, new HashSet<string>(["Play", "stop"], StringComparer.OrdinalIgnoreCase))
            .Add(x => x.EnabledEventsChanged, events => changed = events));

        cut.FindAll("[role=listbox]")[0].QuerySelectorAll("[role=option]")[0].Click();

        changed.Should().BeEquivalentTo("stop");
    }
}
