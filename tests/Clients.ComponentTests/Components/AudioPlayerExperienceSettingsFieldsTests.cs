using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using K7.Shared.Dtos;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class AudioPlayerExperienceSettingsFieldsTests
{
    [Test]
    public void Band_ShouldGoBackToItsPreset_WhenTheChangeIsCancelled()
    {
        using var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLogging();
        ctx.Services.AddLocalization(options => options.ResourcesPath = "Resources");
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        var settings = new AudioPlayerSettingsDto { EqEnabled = true, EqPresetName = "flat", EqBands = new double[10] };
        var cut = ctx.Render<AudioPlayerExperienceSettingsFields>(parameters => parameters
            .Add(p => p.Settings, settings)
            .Add(p => p.Section, AudioSettingsSections.Equalizer));

        cut.Find(".eq-band input").Input("3");
        settings.EqPresetName.Should().Be("custom");

        cut.Find(".eq-band input").Input("0");
        settings.EqPresetName.Should().Be("flat");
    }
}
