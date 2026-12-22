using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;
using K7.Shared;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class LibraryProcessingSettingsSectionTests
{
    [Test]
    public void Toggle_ShouldNotifyParent_WhenSubtitlePreExtractionChanges()
    {
        using var ctx = CreateContext();
        var localizer = Substitute.For<IStringLocalizer<LibraryProcessingSettingsSection>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);

        bool? notified = null;
        var cut = ctx.Render<LibraryProcessingSettingsSection>(parameters => parameters
            .Add(p => p.MediaType, LibraryMediaType.Movie)
            .Add(p => p.SubtitlePreExtractionEnabled, false)
            .Add(p => p.SubtitlePreExtractionEnabledChanged, (bool value) => notified = value));

        cut.Find("label[aria-label='SubtitlePreExtraction'] input").Change(true);

        notified.Should().BeTrue();
    }

    [Test]
    public void Toggle_ShouldNotifyParent_WhenLyricsAutoDownloadChanges()
    {
        using var ctx = CreateContext();
        var localizer = Substitute.For<IStringLocalizer<LibraryProcessingSettingsSection>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);

        bool? notified = null;
        var cut = ctx.Render<LibraryProcessingSettingsSection>(parameters => parameters
            .Add(p => p.MediaType, LibraryMediaType.Music)
            .Add(p => p.LyricsAutoDownloadEnabled, false)
            .Add(p => p.LyricsAutoDownloadEnabledChanged, (bool value) => notified = value));

        cut.Find("label[aria-label='LyricsAutoDownload'] input").Change(true);

        notified.Should().BeTrue();
    }

    [Test]
    public void Render_ShouldDisableLyricsAutoDownload_WhenLyricsDownloadIsOff()
    {
        using var ctx = CreateContext();
        var localizer = Substitute.For<IStringLocalizer<LibraryProcessingSettingsSection>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);

        var cut = ctx.Render<LibraryProcessingSettingsSection>(parameters => parameters
            .Add(p => p.MediaType, LibraryMediaType.Music)
            .Add(p => p.LyricsDownloadEnabled, false)
            .Add(p => p.LyricsAutoDownloadEnabled, true));

        var input = cut.Find("label[aria-label='LyricsAutoDownload'] input");
        input.HasAttribute("disabled").Should().BeTrue();
        input.HasAttribute("checked").Should().BeFalse();
    }

    [Test]
    public void Toggle_ShouldTurnAutoDownloadOff_WhenLyricsDownloadIsTurnedOff()
    {
        using var ctx = CreateContext();
        var localizer = Substitute.For<IStringLocalizer<LibraryProcessingSettingsSection>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);

        bool? download = null;
        bool? autoDownload = null;
        var cut = ctx.Render<LibraryProcessingSettingsSection>(parameters => parameters
            .Add(p => p.MediaType, LibraryMediaType.Music)
            .Add(p => p.LyricsDownloadEnabled, true)
            .Add(p => p.LyricsDownloadEnabledChanged, (bool value) => download = value)
            .Add(p => p.LyricsAutoDownloadEnabled, true)
            .Add(p => p.LyricsAutoDownloadEnabledChanged, (bool value) => autoDownload = value));

        cut.Find("label[aria-label='LyricsDownload'] input").Change(false);

        download.Should().BeFalse();
        autoDownload.Should().BeFalse();
    }

    [Test]
    public void Render_ShouldHideLyricsAutoDownload_WhenLibraryIsNotMusic()
    {
        using var ctx = CreateContext();
        var localizer = Substitute.For<IStringLocalizer<LibraryProcessingSettingsSection>>();
        localizer[Arg.Any<string>()].Returns(call =>
            new LocalizedString(call.Arg<string>(), call.Arg<string>()));
        ctx.Services.AddSingleton(localizer);

        var cut = ctx.Render<LibraryProcessingSettingsSection>(parameters => parameters
            .Add(p => p.MediaType, LibraryMediaType.Movie));

        cut.FindAll("label[aria-label='LyricsAutoDownload']").Should().BeEmpty();
    }

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.Services.AddLogging();
        ctx.Services.AddLocalization();
        var storage = Substitute.For<IDeviceStorageService>();
        storage.Get(PreferenceKeys.SHOW_ADVANCED_SETTINGS, false).Returns(true);
        ctx.Services.AddSingleton(storage);
        return ctx;
    }
}
