using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.Appearance.Commands.UpdateAppearancePreferences;
using K7.Server.Application.Features.CustomNav.Commands.DeleteUserCustomNavLayout;
using K7.Server.Application.Features.UserSettings.Commands.ReleaseInterfaceSettings;
using K7.Server.Application.Features.UserSettings.Queries.GetSettingOverrides;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Shared.Constants;
using K7.Shared.Dtos;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Dtos.Home;
using K7.Shared.Dtos.Requests;
using K7.Shared.Enums;
using K7.Shared.Theming;
using MediatR;

namespace K7.Server.Application.UnitTests.Common.Settings;

[TestFixture]
public class InterfaceChoicesTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private InMemorySettings _settings = null!;

    [SetUp]
    public void SetUp() => _settings = new InMemorySettings();

    [Test]
    public async Task Read_ShouldBeEmpty_WhenTheAccountChoseNothing()
    {
        await StoreAsync(new AppearancePreferencesDto { Default = { AccentColor = "#aabbcc" } });

        (await ReadAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task Read_ShouldListWhatTheAccountChose()
    {
        await _settings.UserSettings.SetAsync(_userId, UserSettingKeys.Language, "fr");
        await _settings.UserSettings.SetAsync(_userId, UserSettingKeys.CustomNavLayout, "{}");
        await _settings.UserSettings.SetAsync(_userId, UserSettingKeys.HomeLayout, "{}");
        await StoreAsync(new AppearancePreferencesDto
        {
            Default = { ThemeId = "midnight", CornerStyle = AppearanceCornerStyle.Round, AudioPlayerOwn = true },
            Cards = new MediaCardPreferencesDto()
        });

        var choices = await ReadAsync();

        choices.Select(choice => choice.Name).Should().Equal(
            InterfaceSettingNames.Language,
            InterfaceSettingNames.Theme,
            InterfaceSettingNames.Corners,
            InterfaceSettingNames.MusicPlayer,
            InterfaceSettingNames.Cards,
            InterfaceSettingNames.Navigation,
            InterfaceSettingNames.Home);
        choices[1].Value!.GetValue<string>().Should().Be("midnight");
        choices[1].Inherited!.GetValue<string>().Should().Be(BuiltInThemes.DefaultDarkId);
        choices[3].IsWhole.Should().BeTrue();
        choices[3].SameAsInherited.Should().BeTrue();
    }

    [Test]
    public async Task Read_ShouldOnlyDetailWhatDiffers_WhenAPageIsPersonal()
    {
        await _settings.ServerSettings.SetAsync(ServerSettingKeys.DefaultCardStyle, MediaCardStyles.Serialize(
            new MediaCardPreferencesDto { Default = { ShowSubtitle = false } }));
        await StoreAsync(new AppearancePreferencesDto
        {
            Default = { VideoPlayerOwn = true, VideoPoster = true },
            DeviceOverrides =
            {
                [DeviceType.TV] = new AppearanceSettingsDto { VideoPlayerOwn = true, VideoPoster = true, VideoLogo = true },
                [DeviceType.Phone] = new AppearanceSettingsDto { VideoPlayerOwn = true, VideoPoster = true }
            },
            Cards = new MediaCardPreferencesDto { Default = { ShowSubtitle = false, Details = [CardDetailField.Year] } }
        });

        var choices = await ReadAsync();

        // The phone shows what every device shows: only the TV is told apart.
        choices[0].Details.Select(detail => (detail.Name, string.Join(",", detail.Scopes))).Should().Equal(
            ("VideoPoster", ""), ("VideoPoster", "TV"), ("VideoLogo", "TV"));
        choices[0].Details[0].Value!.GetValue<bool>().Should().BeTrue();
        choices[0].Details[0].Inherited!.GetValue<bool>().Should().BeFalse();
        choices[1].Details.Should().ContainSingle().Which.Name.Should().Be("Details");
    }

    [Test]
    public async Task Read_ShouldKeepPrivateNames_WhenAnAdministratorLooks()
    {
        var layout = CustomNavLayoutDto.Disabled() with
        {
            Enabled = true,
            Items =
            [
                new CustomNavItemDto { Id = Guid.NewGuid(), Kind = CustomNavItemKind.AppRoute, Route = "/search" },
                new CustomNavItemDto { Id = Guid.NewGuid(), Kind = CustomNavItemKind.AppRoute, Title = "My own name", Route = "/stats" },
                new CustomNavItemDto { Id = Guid.NewGuid(), Kind = CustomNavItemKind.LibraryBrowse, Title = "Secret" }
            ]
        };
        await _settings.UserSettings.SetAsync(_userId, UserSettingKeys.CustomNavLayout, JsonSerializer.Serialize(layout));

        var own = (await ReadAsync()).Single().Details;
        var seen = (await ReadAsync(named: false)).Single().Details;

        own.Select(detail => detail.Name).Should().Equal("Enabled", "Items");
        own[1].Value!.ToJsonString().Should().Be("""["/search","My own name","Secret"]""");
        seen[1].Value!.ToJsonString().Should().Be("""["/search","/stats",{"kind":"LibraryBrowse"}]""");
    }

    [Test]
    public async Task Read_ShouldTellRowsApart_WhenTheHomeIsPersonal()
    {
        var kept = Row("Kept", 0);
        var moved = Row("Moved", 1);
        var gone = Row("Gone", 2);
        var watching = Row("Watching", -1) with { ContinueWatching = true };
        await _settings.ServerSettings.SetAsync(ServerSettingKeys.HomeLayout, Json(watching with { OrderBy = [MediaOrderingOption.LastInteractedDesc] }, kept, moved, gone));
        await _settings.UserSettings.SetAsync(_userId, UserSettingKeys.HomeLayout, Json(
            watching, moved with { Order = 0 }, kept with { Order = 1, PageSize = 5 }, gone with { Order = 2, IsVisible = false }, Row("Mine", 3)));

        var own = (await ReadAsync()).Single().Details;
        var seen = (await ReadAsync(named: false)).Single().Details;

        own.Select(detail => $"{detail.Name} {detail.Value?.ToJsonString()} {detail.Inherited?.ToJsonString()}").Should().Equal(
            """RowsAdded ["Mine"] """,
            """RowsRemoved  ["Gone"]""",
            """RowsChanged ["Kept"] """,
            """RowsOrder ["Watching","Moved","Kept"] ["Watching","Kept","Moved"]""");
        seen[0].Value!.ToJsonString().Should().Be("""[{"kind":"Row"}]""");

        static string Json(params HomeRowConfigDto[] rows) => JsonSerializer.Serialize(new HomeLayoutDto { Rows = rows });

        static HomeRowConfigDto Row(string title, int order) => new()
        {
            Id = Guid.NewGuid(),
            Title = title,
            DisplayType = HomeRowDisplayType.Carousel,
            PageSize = 20,
            ContinueWatching = false,
            IsVisible = true,
            Order = order
        };
    }

    [Test]
    public async Task Read_ShouldGiveEveryTheme_WhenDevicesDiffer()
    {
        await StoreAsync(new AppearancePreferencesDto
        {
            Default = { ThemeId = "midnight" },
            DeviceOverrides = { [DeviceType.TV] = new AppearanceSettingsDto { ThemeId = "graphite" } }
        });

        (await ReadAsync()).Single().Value!.AsArray().Select(value => value!.GetValue<string>())
            .Should().Equal("midnight", "graphite");
    }

    [Test]
    public async Task Read_ShouldLeaveTheHomeOut_WhenASharedProfileIsActive()
    {
        await _settings.UserSettings.SetAsync(_userId, UserSettingKeys.HomeLayout, "{}");

        (await ReadAsync(Guid.NewGuid())).Should().BeEmpty();
    }

    [Test]
    public async Task Release_ShouldOnlyGiveBackWhatIsNamed()
    {
        await StoreAsync(new AppearancePreferencesDto
        {
            Default = { ThemeId = "midnight", AccentColor = "#aabbcc", VideoPlayerOwn = true },
            DeviceOverrides = { [DeviceType.TV] = new AppearanceSettingsDto { ThemeId = "graphite" } }
        });
        var sender = Substitute.For<ISender>();

        await ReleaseAsync(sender, InterfaceSettingNames.Theme, InterfaceSettingNames.Navigation);

        await sender.Received(1).Send(Arg.Any<DeleteUserCustomNavLayoutCommand>(), Arg.Any<CancellationToken>());
        await sender.Received(1).Send(
            Arg.Is<UpdateAppearancePreferencesCommand>(command =>
                command.Preferences.Default.ThemeId == null
                && command.Preferences.Default.AccentColor == "#aabbcc"
                && command.Preferences.Default.VideoPlayerOwn
                && command.Preferences.DeviceOverrides[DeviceType.TV].ThemeId == null),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Release_ShouldLeaveTheAppearanceAlone_WhenOnlyTheLanguageIsNamed()
    {
        await _settings.UserSettings.SetAsync(_userId, UserSettingKeys.Language, "fr");
        await StoreAsync(new AppearancePreferencesDto { Default = { ThemeId = "midnight" } });
        var sender = Substitute.For<ISender>();

        await ReleaseAsync(sender, InterfaceSettingNames.Language);

        (await ReadAsync()).Should().ContainSingle().Which.Name.Should().Be(InterfaceSettingNames.Theme);
        await sender.DidNotReceive().Send(Arg.Any<UpdateAppearancePreferencesCommand>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Validator_ShouldRefuseValuesAndUnknownNames()
    {
        var validator = new ReleaseInterfaceSettingsCommandValidator();

        validator.Validate(Command([InterfaceSettingNames.Theme])).IsValid.Should().BeTrue();
        validator.Validate(Command(["unknown"])).IsValid.Should().BeFalse();
        validator.Validate(new ReleaseInterfaceSettingsCommand
        {
            Patch = new SettingsPatchDto { Values = new() { ["theme"] = "midnight" } }
        }).IsValid.Should().BeFalse();
    }

    private static ReleaseInterfaceSettingsCommand Command(string[] names) =>
        new() { Patch = new SettingsPatchDto { FollowServer = [.. names] } };

    private async Task ReleaseAsync(ISender sender, params string[] names)
    {
        var user = Substitute.For<IUser>();
        user.Id.Returns(_userId);
        await new ReleaseInterfaceSettingsCommandHandler(_settings.UserSettings, user, sender)
            .Handle(Command(names), CancellationToken.None);
    }

    private Task StoreAsync(AppearancePreferencesDto preferences) =>
        _settings.UserSettings.SetAsync(_userId, UserSettingKeys.Appearance, JsonSerializer.Serialize(preferences));

    private Task<IReadOnlyList<SettingOverrideDto>> ReadAsync(Guid? sharedProfileId = null, bool named = true) =>
        InterfaceChoicesReader.ReadAsync(
            _settings.UserSettings,
            _settings.ServerSettings,
            Substitute.For<IApplicationDbContext>(),
            new SettingsScope(_userId, sharedProfileId),
            named,
            CancellationToken.None);
}
