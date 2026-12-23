using System.Text.Json;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.CardPages.Commands.DeleteUserCardPageLayout;
using K7.Server.Application.Features.CardPages.Commands.UpdateUserCardPageLayout;
using K7.Server.Application.Features.CardPages.Queries.GetEffectiveCardPageLayout;
using K7.Server.Application.Features.GeneralPreferences.Commands.DeleteUserGeneralPreferences;
using K7.Server.Application.Features.GeneralPreferences.Commands.UpdateUserGeneralPreferences;
using K7.Server.Application.UnitTests.Common.Settings;
using K7.Server.Domain.Settings;
using K7.Shared.CustomNav;
using K7.Shared.Dtos;
using K7.Shared.Dtos.CustomNav;
using K7.Shared.Enums;

namespace K7.Server.Application.UnitTests.Features.CardPages;

[TestFixture]
public class CardPageLayoutTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private InMemorySettings _settings = null!;

    [SetUp]
    public void SetUp() => _settings = new InMemorySettings();

    [Test]
    public void Arrange_ShouldPutUnknownCardsLast_AndDropTheOnesThatAreGone()
    {
        var layout = Layout(new() { Card = "c" }, new() { Card = "gone" }, new() { Card = "a", Hidden = true });

        var entries = CardPageCards.Arrange(layout, ["a", "b", "c"]);

        entries.Select(entry => entry.Card).Should().Equal("c", "a", "b");
        entries[1].Hidden.Should().BeTrue();
    }

    [Test]
    public async Task Get_ShouldFollowTheServer_UntilTheAccountArrangesThePage()
    {
        (await GetAsync()).Entries.Should().BeEmpty();

        await _settings.ServerSettings.SetAsync(ServerSettingKeys.MySpaceCards, JsonSerializer.Serialize(Layout(new CardPageEntryDto { Card = CardPageCards.Stats })));
        (await GetAsync()).Entries.Should().ContainSingle().Which.Card.Should().Be(CardPageCards.Stats);

        await _settings.UserSettings.SetAsync(_userId, UserSettingKeys.MySpaceCards, JsonSerializer.Serialize(Layout(new CardPageEntryDto { Card = CardPageCards.History })));
        (await GetAsync()).Entries.Should().ContainSingle().Which.Card.Should().Be(CardPageCards.History);
    }

    [Test]
    public async Task Get_ShouldFollowTheServer_WhenTheStoredArrangementCannotBeRead()
    {
        await _settings.UserSettings.SetAsync(_userId, UserSettingKeys.MySpaceCards, "not json");

        (await GetAsync()).Entries.Should().BeEmpty();
    }

    [Test]
    public async Task SaveAndReset_ShouldTellTheOtherDevices()
    {
        var user = Substitute.For<IUser>();
        user.Id.Returns(_userId);
        user.IdentityId.Returns("identity-user");
        var notifier = Substitute.For<IUserCardPagesNotifier>();

        await new UpdateUserCardPageLayoutCommandHandler(_settings.UserSettings, user, notifier)
            .Handle(new UpdateUserCardPageLayoutCommand { Page = CardPage.MySpace, Layout = Layout() }, CancellationToken.None);
        await notifier.Received(1).NotifyCardPagesUpdatedAsync("identity-user", Arg.Any<CancellationToken>());

        await new DeleteUserCardPageLayoutCommandHandler(_settings.UserSettings, user, notifier)
            .Handle(new DeleteUserCardPageLayoutCommand(CardPage.MySpace), CancellationToken.None);
        await notifier.Received(2).NotifyCardPagesUpdatedAsync("identity-user", Arg.Any<CancellationToken>());

        await new UpdateUserGeneralPreferencesCommandHandler(_settings.UserSettings, user, notifier)
            .Handle(new UpdateUserGeneralPreferencesCommand { Settings = new GeneralPreferencesDto() }, CancellationToken.None);
        await new DeleteUserGeneralPreferencesCommandHandler(_settings.UserSettings, user, notifier)
            .Handle(new DeleteUserGeneralPreferencesCommand(), CancellationToken.None);
        await notifier.Received(4).NotifyCardPagesUpdatedAsync("identity-user", Arg.Any<CancellationToken>());
    }

    [Test]
    public void Validator_ShouldRefuseWhatIsNotACardOfThePage()
    {
        var item = new CustomNavItemDto { Id = Guid.NewGuid(), Kind = CustomNavItemKind.AppRoute, Route = "/search" };

        IsValid(new() { Card = CardPageCards.Stats }, new() { Item = item }).Should().BeTrue();
        IsValid(new CardPageEntryDto { Card = CardPageCards.Discover }).Should().BeFalse("it is a card of Explore");
        IsValid(new CardPageEntryDto()).Should().BeFalse();
        IsValid(new CardPageEntryDto { Card = CardPageCards.Stats, Item = item }).Should().BeFalse();
        IsValid(new() { Card = CardPageCards.Stats }, new() { Card = CardPageCards.Stats }).Should().BeFalse();
        IsValid(new() { Item = item }, new() { Item = item }).Should().BeFalse();
    }

    private static bool IsValid(params CardPageEntryDto[] entries) =>
        new UpdateUserCardPageLayoutCommandValidator()
            .Validate(new UpdateUserCardPageLayoutCommand { Page = CardPage.MySpace, Layout = Layout(entries) }).IsValid;

    private static CardPageLayoutDto Layout(params CardPageEntryDto[] entries) => new() { Entries = entries };

    private Task<CardPageLayoutDto> GetAsync()
    {
        var user = Substitute.For<IUser>();
        user.Id.Returns(_userId);
        return new GetEffectiveCardPageLayoutQueryHandler(
            _settings.UserSettings,
            _settings.ServerSettings,
            Substitute.For<IApplicationDbContext>(),
            Substitute.For<IIdentityService>(),
            user).Handle(new GetEffectiveCardPageLayoutQuery(CardPage.MySpace), CancellationToken.None);
    }
}
