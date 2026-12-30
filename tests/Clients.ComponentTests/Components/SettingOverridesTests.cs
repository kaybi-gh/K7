using System.Text.Json.Nodes;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using K7.Shared.Extensions;
using K7.Shared.Interfaces;
using K7.Shared.Theming;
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

        var mark = cut.Find("[data-testid='setting-override']");
        mark.TextContent.Should().Contain("30 s");
        mark.QuerySelector("button")!.Click();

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

    [Test]
    public void Row_ShouldShowTheMarkOfItsChoice_WhenItsOwnNameDiffers()
    {
        var choice = AppearanceChoices.Choice(InterfaceSettingNames.Theme, "midnight", "default-dark");

        var cut = _ctx.Render<K7SettingRow>(p => p
            .Add(c => c.SettingId, "AppearanceSettingsPanel.Theme")
            .Add(c => c.OverrideId, SettingIds.Interface(InterfaceSettingNames.Theme))
            .Add(c => c.Label, "Theme")
            .AddCascadingValue(new SettingOverrides([choice], Follow)));

        cut.FindAll("[data-testid='setting-override']").Should().ContainSingle();
    }

    [Test]
    public void PageMark_ShouldGiveTheWholePageBack()
    {
        var choice = AppearanceChoices.Whole(InterfaceSettingNames.Navigation);
        var cut = _ctx.Render<SettingPageOverride>(p => p
            .Add(c => c.SettingId, SettingIds.Interface(InterfaceSettingNames.Navigation))
            .Add(c => c.Label, "Navigation")
            .AddCascadingValue(new SettingOverrides([choice], Follow)));

        cut.Find("button").Click();

        _followed.Should().ContainSingle().Which.Name.Should().Be(InterfaceSettingNames.Navigation);
    }

    [TestCase(InterfaceSettingNames.MediaPages)]
    [TestCase(InterfaceSettingNames.MusicPlayer)]
    [TestCase(InterfaceSettingNames.VideoPlayer)]
    [TestCase(InterfaceSettingNames.Cards)]
    [TestCase(InterfaceSettingNames.Navigation)]
    [TestCase(InterfaceSettingNames.Home)]
    [TestCase(InterfaceSettingNames.Explore)]
    [TestCase(InterfaceSettingNames.MySpace)]
    public void PageMark_ShouldNameWhatIsPersonal(string name)
    {
        var cut = _ctx.Render<SettingPageOverride>(p => p
            .Add(c => c.SettingId, SettingIds.Interface(name))
            .Add(c => c.Label, name)
            .AddCascadingValue(new SettingOverrides([AppearanceChoices.Whole(name)], Follow)));

        cut.Find("p").TextContent.Should().NotBeEmpty().And.NotContain("Hint.");
    }

    [Test]
    public void List_ShouldKeepOneCategory_WhenFiltered()
    {
        var volume = new SettingOverrideDto { Section = InheritedSettingsSectionNames.AudioPlayer, Name = "loudnessTargetLufs", Value = -14, Inherited = -14 };
        var cut = _ctx.Render<SettingOverridesList>(p => p
            .Add(c => c.Choices, [SkipBack, volume, AppearanceChoices.Whole(InterfaceSettingNames.Home)])
            .Add(c => c.FollowServer, choice => Follow(choice)));
        cut.FindAll(".setting-overrides__category").Should().HaveCount(3);

        cut.FindAll("[role=radio]")[1].Click();

        cut.FindAll(".setting-overrides__category").Should().ContainSingle();
        cut.Find("[role=table] a").GetAttribute("href").Should().StartWith("/settings/interface/home#");
    }

    [Test]
    public void List_ShouldShowWhatDiffers_WhenAPageIsPersonalAsAWhole()
    {
        var page = AppearanceChoices.Whole(InterfaceSettingNames.Navigation,
        [
            new() { Name = "Enabled", Value = true, Inherited = false },
            new() { Name = "Items", Value = new JsonArray("/search", "Films", new JsonObject { ["kind"] = "Collection" }), Inherited = new JsonArray() }
        ]);
        var cut = _ctx.Render<SettingOverridesList>(p => p
            .Add(c => c.Choices, [page])
            .Add(c => c.FollowServer, choice => Follow(choice)));

        cut.FindAll("[role=rowheader]").Should().HaveCount(2);
        cut.Markup.Should().Contain("Films, Collection").And.NotContain("/search");
        cut.FindAll("button").Should().ContainSingle().Which.Click();
        _followed.Should().ContainSingle().Which.Should().Be(page);
    }

    /// <summary>Every option of the pages that are personal as a whole, so none shows its internal name.</summary>
    [Test]
    public void DetailTexts_ShouldNameEveryOption()
    {
        var own = new AppearanceSettingsDto
        {
            MediaPageHero = MediaHeroStyle.Cut,
            MediaPageHeroSize = MediaHeroSize.Half,
            MediaPagePoster = true,
            MediaPageLists = MediaListStyle.Grid,
            MediaPageGridMore = true,
            MediaPageHideSimilar = true,
            MediaPageHideSamePerson = true,
            MediaPageOverrides = { [MediaPageKind.Movie] = new MediaPageSkinDto { Hero = MediaHeroStyle.Banner } },
            SeasonPage = SeasonPageLayout.Grid,
            AudioBackground = AudioPlayerBackground.Plain,
            AudioLayout = AudioPlayerLayout.Centered,
            AudioArtwork = AudioArtworkShape.Round,
            AudioTitle = AudioTitlePosition.Above,
            AudioSeek = AudioSeekStyle.Ring,
            AudioWaveform = AudioWaveformStyle.Solid,
            AudioAccent = PlayerAccent.Theme,
            MiniPlayer = MiniPlayerPlacement.Bottom,
            VideoControls = VideoControlsLayout.Stacked,
            VideoCenterControls = true,
            VideoPoster = true,
            VideoLogo = true,
            VideoAccent = PlayerAccent.Theme
        };
        var cards = new MediaCardPreferencesDto
        {
            Default = { ShowTitle = false, ShowSubtitle = false, Details = [CardDetailField.Year], DetailsPlacement = CardDetailPlacement.Hover, Hover = CardHoverStyle.Zoom },
            Overrides = { [CardMediaGroup.Music] = new MediaCardStyleDto { Hover = CardHoverStyle.Lift } }
        };
        var choices = AppearanceChoices.List(new AppearancePreferencesDto { Default = own, Cards = cards }, BuiltInThemes.DefaultDarkId, null, []).ToList();
        choices.Add(AppearanceChoices.Whole(InterfaceSettingNames.Navigation,
        [
            new() { Name = "Placement", Value = "Bar", Inherited = "FeedRow" },
            new() { Name = "ShowOn", Value = new JsonArray("Home", "Explore", "MySpace", "Settings", "Media"), Inherited = new JsonArray("Home", "ExploreFeeds") },
            new() { Name = "Devices", Value = new JsonArray("Desktop", "Phone", "Tv"), Inherited = new JsonArray() },
            new() { Name = "BarShowIcons", Value = true, Inherited = false },
            new() { Name = "FeedRowTitle", Value = "Mine" }
        ]));
        choices.Add(AppearanceChoices.Whole(InterfaceSettingNames.Home,
            [.. new[] { "RowsAdded", "RowsRemoved", "RowsChanged", "RowsOrder", "ShowSeeAll" }.Select(name => new SettingOverrideDetailDto { Name = name })]));
        var texts = new InheritedSettingTexts(_ctx.Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizerFactory>());

        var raw = choices.Where(choice => choice.IsWhole).SelectMany(choice => choice.Details.SelectMany(detail => new[]
        {
            (detail.Name, Shown: texts.DetailLabel(choice, detail), Internal: detail.Name),
            (detail.Name, Shown: texts.DetailValue(choice, detail), Internal: detail.Name == "FeedRowTitle" ? "" : detail.Value?.ToString() ?? ""),
            (detail.Name, Shown: texts.DetailInherited(choice, detail), Internal: detail.Inherited?.ToString() ?? "")
        })).Where(text => text.Shown.Length == 0 || IsInternal(text.Shown, text.Internal));

        choices.SelectMany(choice => choice.Details).Should().HaveCountGreaterThan(30);
        raw.Should().BeEmpty();

        // One word can be its own English text: only names made of several words give themselves away.
        static bool IsInternal(string shown, string name) =>
            shown == name && name.Skip(1).Any(char.IsUpper);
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
        .. InterfaceSettingNames.All.Select(name =>
            new TestCaseData(InheritedSettingsSectionNames.Interface, name, (JsonNode?)JsonValue.Create("en")).SetArgDisplayNames("interface", name)),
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
