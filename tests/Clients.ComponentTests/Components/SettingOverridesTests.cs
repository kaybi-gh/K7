using System.Text.Json.Nodes;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Extensions;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class SettingOverridesTests
{
    private static readonly SettingOverrideDto SkipBack = new()
    {
        Section = InheritedSettingsSectionNames.VideoPlayer,
        Name = "skipBackSeconds",
        Value = 15,
        Inherited = 30
    };

    private BunitContext _ctx = null!;
    private List<SettingOverrideDto> _followed = null!;

    [SetUp]
    public void SetUp()
    {
        _ctx = new BunitContext();
        _ctx.Services.AddLogging();
        _ctx.Services.AddLocalization(options => options.ResourcesPath = "Resources");
        _ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        _ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _followed = [];
    }

    [TearDown]
    public void TearDown() => _ctx.Dispose();

    [Test]
    public void Row_ShouldShowNoMark_WhenTheSettingFollowsTheServer()
    {
        var cut = RenderRow("video-player.showChapterTicks");

        cut.FindAll("[data-testid='setting-override']").Should().BeEmpty();
    }

    [Test]
    public void Row_ShouldShowServerValueAndFollowIt_WhenTheSettingWasChosen()
    {
        var cut = RenderRow("video-player.skipBackSeconds");

        var follow = cut.Find("[data-testid='setting-override'] button");
        follow.TextContent.Should().Contain("30 s");
        follow.Click();

        _followed.Should().ContainSingle().Which.Should().Be(SkipBack);
    }

    [Test]
    public void Find_ShouldOnlySeeTheLibraryOnScreen()
    {
        var libraryId = Guid.NewGuid();
        var choice = new SettingOverrideDto
        {
            Section = InheritedSettingsSectionNames.TrackSelection,
            Name = "preferredAudioLanguage",
            LibraryId = libraryId,
            Value = "ja",
            Inherited = "fr"
        };
        var id = SettingIds.Tracks(nameof(TrackSelectionPreferencesDto.PreferredAudioLanguage));

        new SettingOverrides([choice], Follow).Find(id).Should().BeNull();
        new SettingOverrides([choice], Follow, libraryId).Find(id).Should().Be(choice);
        new SettingOverrides([SkipBack], Follow, libraryId).Find("video-player.skipBackSeconds").Should().Be(SkipBack);
    }

    [Test]
    public void List_ShouldBeReadOnly_WhenNoCallbackIsGiven()
    {
        var cut = _ctx.Render<SettingOverridesList>(p => p.Add(c => c.Choices, [SkipBack]));

        cut.Markup.Should().Contain("15 s").And.Contain("30 s");
        cut.FindAll("button").Should().BeEmpty();
    }

    /// <summary>A new setting without a name here would be missing from the differences.</summary>
    [TestCaseSource(nameof(AllSettings))]
    public void Texts_ShouldNameEverySetting(string section, string name, JsonNode? value)
    {
        var choice = new SettingOverrideDto { Section = section, Name = name, Value = value, Inherited = value };
        if (InheritedSettingTexts.Unlisted.Contains(SettingIds.Of(section, name)))
            return;

        InheritedSettingTexts.IsListed(choice).Should().BeTrue();
        InheritedSettingTexts.Href(choice).Should().StartWith("/settings/");

        var texts = new InheritedSettingTexts(_ctx.Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizerFactory>());
        texts.Label(choice).Should().NotBeEmpty();
        texts.Value(choice).Should().NotBeEmpty();
    }

    [Test]
    public async Task FollowServer_ShouldSendOnePatchPerSectionAndLibrary()
    {
        var service = Substitute.For<IUserPreferencesService>();

        await service.FollowServerAsync([SkipBack, SkipBack with { Name = "playThemeSongs" }, SkipBack with { Section = "audio-player" }]);

        await service.Received(1).PatchUserSettingsAsync(
            "video-player", Arg.Is<SettingsPatchDto>(p => p.FollowServer.Count == 2 && p.Values.Count == 0), null, Arg.Any<CancellationToken>());
        await service.Received(1).PatchUserSettingsAsync(
            "audio-player", Arg.Is<SettingsPatchDto>(p => p.FollowServer.Count == 1), null, Arg.Any<CancellationToken>());
    }

    private static IEnumerable<TestCaseData> AllSettings() =>
    [
        .. Of(InheritedSettingsSectionNames.VideoPlayer, new VideoPlayerSettingsDto { RememberTrackSelection = true }),
        .. Of(InheritedSettingsSectionNames.AudioPlayer, new AudioPlayerSettingsDto { RememberMusicSession = true }),
        .. Of(InheritedSettingsSectionNames.VideoPlaybackPolicy, new VideoPlaybackPolicySettingsDto()),
        .. Of(InheritedSettingsSectionNames.AudioPlaybackPolicy, new AudioPlaybackPolicySettingsDto()),
        .. Of(InheritedSettingsSectionNames.TrackSelection, new TrackSelectionPreferencesDto { FallbackAudioLanguage = "en" })
    ];

    // Every property of the DTO, through the JSON the API sends.
    private static IEnumerable<TestCaseData> Of<T>(string section, T settings)
        where T : class
    {
        var json = System.Text.Json.JsonSerializer.SerializeToNode(settings, K7.Shared.Json.K7JsonSerializerOptions.CreateDefault())!.AsObject();
        return json.Select(property => new TestCaseData(section, property.Key, property.Value?.DeepClone())
            .SetArgDisplayNames(section, property.Key));
    }

    private Task Follow(SettingOverrideDto choice)
    {
        _followed.Add(choice);
        return Task.CompletedTask;
    }

    private IRenderedComponent<K7SettingRow> RenderRow(string settingId) =>
        _ctx.Render<K7SettingRow>(p => p
            .Add(c => c.SettingId, settingId)
            .Add(c => c.Label, "Setting")
            .AddCascadingValue(new SettingOverrides([SkipBack], Follow)));
}
