using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Settings;
using K7.Server.Application.Features.Appearance.Commands.UpdateAppearancePreferences;
using K7.Server.Application.Features.CardPages.Commands.DeleteUserCardPageLayout;
using K7.Server.Application.Features.CustomNav.Commands.DeleteUserCustomNavLayout;
using K7.Server.Application.Features.GeneralPreferences.Commands.DeleteUserGeneralPreferences;
using K7.Server.Application.Features.UserSettings.Commands.ReleaseInterfaceSettings;
using K7.Server.Application.Features.UserSettings.Queries.GetSettingOverrides;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Server.Infrastructure.Database.Context.Data;
using K7.Shared.Constants;
using K7.Shared.CustomNav;
using K7.Shared.Dtos;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Dtos.Home;
using K7.Shared.Dtos.Requests;
using K7.Shared.Enums;
using K7.Shared.Theming;
using MediatR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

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
    public async Task Read_ShouldTellWhatWasArranged_WhenAPageOfCardsIsPersonal()
    {
        var layout = new CardPageLayoutDto
        {
            Entries =
            [
                new() { Card = CardPageCards.History },
                new() { Card = CardPageCards.Playlists, Hidden = true },
                new() { Item = new CustomNavItemDto { Id = Guid.NewGuid(), Kind = CustomNavItemKind.AppRoute, Route = "/search" } }
            ]
        };
        await _settings.UserSettings.SetAsync(_userId, UserSettingKeys.MySpaceCards, JsonSerializer.Serialize(layout));

        var choice = (await ReadAsync()).Should().ContainSingle().Subject;

        choice.Name.Should().Be(InterfaceSettingNames.MySpace);
        choice.Details.Select(detail => detail.Name).Should().Equal("CardsHidden", "CardsAdded", "CardsOrder");
        choice.Details[0].Value!.AsArray().Single()!.GetValue<string>().Should().Be(CardPageCards.Playlists);
    }

    [TestCase(ExploreTapAction.Browse)]
    [TestCase(ExploreTapAction.Suggestions)]
    public async Task Read_ShouldTellWhatAClickOpens_EvenWhenOnlyThatWasChosen(ExploreTapAction chosen)
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        await using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(connection).Options);
        await context.Database.EnsureCreatedAsync();
        var group = new LibraryGroup { Id = Guid.NewGuid(), Title = "Films", MediaType = LibraryMediaType.Movie };
        context.LibraryGroups.Add(group);
        context.Libraries.Add(new Library
        {
            Id = Guid.NewGuid(),
            LibraryGroupId = group.Id,
            MediaType = LibraryMediaType.Movie,
            Title = "Films",
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en"
        });
        await context.SaveChangesAsync();
        await _settings.UserSettings.SetAsync(_userId, UserSettingKeys.GeneralPreferences, JsonSerializer.Serialize(
            new GeneralPreferencesDto { ExploreTapActions = { [group.Id] = chosen } }));

        var choice = (await ReadAsync(context: context)).Should().ContainSingle().Subject;

        // A choice equal to the default is listed too: it stays when the default moves.
        choice.Name.Should().Be(InterfaceSettingNames.Explore);
        if (chosen == ExploreTapAction.Suggestions)
        {
            choice.Details.Should().BeEmpty();
            return;
        }

        var detail = choice.Details.Should().ContainSingle().Subject;
        detail.Name.Should().Be("CardsBrowse");
        string.Join(",", detail.Value!.AsArray().Select(title => title!.GetValue<string>())).Should().Be("Films");
        (detail.Inherited?.AsArray().Count ?? 0).Should().Be(0);
    }

    [Test]
    public async Task Release_ShouldGiveBackTheClickWithTheCardsOfExplore()
    {
        var sender = Substitute.For<ISender>();

        await ReleaseAsync(sender, InterfaceSettingNames.Explore);

        await sender.Received(1).Send(new DeleteUserCardPageLayoutCommand(CardPage.Explore), Arg.Any<CancellationToken>());
        await sender.Received(1).Send(new DeleteUserGeneralPreferencesCommand(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Release_ShouldGiveBackTheRightPageOfCards()
    {
        var sender = Substitute.For<ISender>();

        await ReleaseAsync(sender, InterfaceSettingNames.MySpace);

        await sender.Received(1).Send(new DeleteUserCardPageLayoutCommand(CardPage.MySpace), Arg.Any<CancellationToken>());
        await sender.DidNotReceive().Send(new DeleteUserCardPageLayoutCommand(CardPage.Explore), Arg.Any<CancellationToken>());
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

    private Task<IReadOnlyList<SettingOverrideDto>> ReadAsync(Guid? sharedProfileId = null, bool named = true, IApplicationDbContext? context = null) =>
        InterfaceChoicesReader.ReadAsync(
            _settings.UserSettings,
            _settings.ServerSettings,
            context ?? Substitute.For<IApplicationDbContext>(),
            new SettingsScope(_userId, sharedProfileId),
            named,
            CancellationToken.None);
}
