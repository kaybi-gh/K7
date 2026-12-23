using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7SettingsActionBarTests
{
    // navigation.js does not open another sub-page over changes that are not saved.
    [TestCase(true, false, true)]
    [TestCase(false, false, false)]
    [TestCase(true, true, false)]
    public void Render_ShouldMarkThePageUnsaved_WhenChangesWaitForSave(bool isDirty, bool autoSave, bool expected)
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(Substitute.For<IK7DialogService>());

        var cut = ctx.Render<K7SettingsActionBar>(p => p
            .Add(x => x.IsDirty, isDirty)
            .Add(x => x.AutoSave, autoSave));

        cut.FindAll("[data-unsaved]").Should().HaveCount(expected ? 1 : 0);
    }
}
