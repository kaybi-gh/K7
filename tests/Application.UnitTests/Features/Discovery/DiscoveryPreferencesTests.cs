using System.Text.Json;
using FluentValidation.TestHelper;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Commands.DeleteDefaultDiscoveryPreferences;
using K7.Server.Application.Features.Discovery.Commands.DeleteDiscoveryPreferences;
using K7.Server.Application.Features.Discovery.Commands.UpdateDefaultDiscoveryPreferences;
using K7.Server.Application.Features.Discovery.Commands.UpdateDiscoveryPreferences;
using K7.Server.Application.Features.Discovery.Queries.GetDefaultDiscoveryPreferences;
using K7.Server.Application.Features.Discovery.Queries.GetDiscoveryPreferences;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.UnitTests.Features.Discovery;

[TestFixture]
public class DiscoveryPreferencesTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private IUserSettingsService _userSettings = null!;
    private IServerSettingsService _serverSettings = null!;
    private IUser _currentUser = null!;
    private DiscoveryPreferencesService _service = null!;

    [SetUp]
    public void SetUp()
    {
        _userSettings = Substitute.For<IUserSettingsService>();
        _serverSettings = Substitute.For<IServerSettingsService>();
        _currentUser = Substitute.For<IUser>();
        _currentUser.Id.Returns(_userId);
        _service = new DiscoveryPreferencesService(_userSettings, _serverSettings);
    }

    private static DiscoveryPreferencesDto Preferences(params (string Kind, bool Enabled)[] rows) =>
        new() { Rows = [.. rows.Select(r => new DiscoveryRowPreferenceDto { Kind = r.Kind, Enabled = r.Enabled })] };

    private void SetOwn(string json) =>
        _userSettings.GetAsync(_userId, UserSettingKeys.DiscoveryPreferences, Arg.Any<CancellationToken>()).Returns(json);

    private void SetDefault(DiscoveryPreferencesDto preferences) =>
        _serverSettings.GetAsync(ServerSettingKeys.DiscoveryPreferences, Arg.Any<CancellationToken>())
            .Returns(JsonSerializer.Serialize(preferences));

    [Test]
    public void Normalize_ShouldListEveryKindInTheBuiltInOrder_WhenNothingWasChosen()
    {
        var rows = DiscoveryPreferencesRules.Normalize(null).Rows;

        rows.Select(r => r.Kind).Should().Equal(DiscoveryPreferencesRules.Kinds);
        rows.Should().OnlyContain(r => r.Enabled);
        DiscoveryPreferencesRules.IsBuiltIn(null).Should().BeTrue();
    }

    [Test]
    public void Normalize_ShouldCleanTheLanguagesAndTheCountry_AndKeepTheSwitches()
    {
        var preferences = new DiscoveryPreferencesDto
        {
            Languages = [" FR", "en", "fr", "english", "e1", ""],
            Region = " fr ",
            HideAvailable = true,
            HideRequested = true
        };

        var normalized = DiscoveryPreferencesRules.Normalize(preferences);

        normalized.Languages.Should().Equal("fr", "en");
        normalized.Region.Should().Be("FR");
        normalized.HideAvailable.Should().BeTrue();
        normalized.HideRequested.Should().BeTrue();
        DiscoveryPreferencesRules.Normalize(new DiscoveryPreferencesDto { Region = "France" }).Region.Should().BeNull();
    }

    [Test]
    public void IsBuiltIn_ShouldBeFalse_AsSoonAsSomethingIsNarrowed()
    {
        DiscoveryPreferencesRules.IsBuiltIn(new DiscoveryPreferencesDto { Languages = ["fr"] }).Should().BeFalse();
        DiscoveryPreferencesRules.IsBuiltIn(new DiscoveryPreferencesDto { Region = "FR" }).Should().BeFalse();
        DiscoveryPreferencesRules.IsBuiltIn(new DiscoveryPreferencesDto { HideAvailable = true }).Should().BeFalse();
        DiscoveryPreferencesRules.IsBuiltIn(new DiscoveryPreferencesDto { HideRequested = true }).Should().BeFalse();
    }

    [Test]
    public void Normalize_ShouldKeepTheChoices_DropWhatItDoesNotKnow_AndAddWhatIsMissingLast()
    {
        var preferences = Preferences(
            (DiscoveryRowKinds.Trakt, true),
            ("Unknown", true),
            (DiscoveryRowKinds.Trending, false),
            (DiscoveryRowKinds.Trakt, false));

        var rows = DiscoveryPreferencesRules.Normalize(preferences).Rows;

        rows.Select(r => (r.Kind, r.Enabled)).Should().Equal(
        [
            (DiscoveryRowKinds.Trakt, true),
            (DiscoveryRowKinds.Trending, false),
            (DiscoveryRowKinds.BecauseYouWatched, true),
            (DiscoveryRowKinds.MoreFromPerson, true),
            (DiscoveryRowKinds.BecauseYouLike, true),
            (DiscoveryRowKinds.Upcoming, true),
            .. DiscoveryRowKinds.Music.Select(kind => (kind, true))
        ]);
        DiscoveryPreferencesRules.IsBuiltIn(preferences).Should().BeFalse();
    }

    [Test]
    public async Task GetEffective_ShouldGiveTheChoiceOfTheAccount_BeforeTheDefaultOfTheServer()
    {
        SetOwn(JsonSerializer.Serialize(Preferences((DiscoveryRowKinds.Trending, false))));
        SetDefault(Preferences((DiscoveryRowKinds.Trakt, false)));

        var rows = (await _service.GetEffectiveAsync(_userId)).Rows;

        rows[0].Kind.Should().Be(DiscoveryRowKinds.Trending);
        rows[0].Enabled.Should().BeFalse();
        rows.Single(r => r.Kind == DiscoveryRowKinds.Trakt).Enabled.Should().BeTrue();
    }

    [Test]
    public async Task GetEffective_ShouldFollowTheDefaultOfTheServer_WhenTheAccountChoseNothing()
    {
        SetDefault(Preferences((DiscoveryRowKinds.Trakt, false)));

        var rows = (await _service.GetEffectiveAsync(_userId)).Rows;

        rows[0].Kind.Should().Be(DiscoveryRowKinds.Trakt);
        rows[0].Enabled.Should().BeFalse();
    }

    [Test]
    public async Task GetEffective_ShouldShowEveryRow_WhenNobodyChoseAnything()
    {
        var preferences = await _service.GetEffectiveAsync(_userId);

        DiscoveryPreferencesRules.IsBuiltIn(preferences).Should().BeTrue();
    }

    [Test]
    public async Task GetEffective_ShouldFallBack_WhenTheSavedChoiceCannotBeRead()
    {
        SetOwn("not json");

        var preferences = await _service.GetEffectiveAsync(_userId);

        DiscoveryPreferencesRules.IsBuiltIn(preferences).Should().BeTrue();
    }

    [Test]
    public async Task Get_ShouldGiveTheRowsOfTheSignedInAccount()
    {
        SetOwn(JsonSerializer.Serialize(Preferences((DiscoveryRowKinds.Trending, false))));
        var handler = new GetDiscoveryPreferencesQueryHandler(_currentUser, _service);

        var preferences = await handler.Handle(new GetDiscoveryPreferencesQuery(), CancellationToken.None);

        preferences.Rows[0].Kind.Should().Be(DiscoveryRowKinds.Trending);
    }

    [Test]
    public async Task Get_ShouldRefuse_WhenNobodyIsSignedIn()
    {
        _currentUser.Id.Returns((Guid?)null);
        var handler = new GetDiscoveryPreferencesQueryHandler(_currentUser, _service);

        var act = () => handler.Handle(new GetDiscoveryPreferencesQuery(), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
    }

    [Test]
    public async Task Update_ShouldKeepTheChoiceOfTheAccount_WithEveryKindListed()
    {
        var handler = new UpdateDiscoveryPreferencesCommandHandler(_currentUser, _service);

        await handler.Handle(
            new UpdateDiscoveryPreferencesCommand { Preferences = Preferences((DiscoveryRowKinds.Trakt, false)) },
            CancellationToken.None);

        await _userSettings.Received(1).SetAsync(
            _userId,
            UserSettingKeys.DiscoveryPreferences,
            Arg.Is<string>(json => Saved(json).Rows.Count == DiscoveryPreferencesRules.Kinds.Count
                && Saved(json).Rows[0].Kind == DiscoveryRowKinds.Trakt
                && !Saved(json).Rows[0].Enabled),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Delete_ShouldForgetTheChoiceOfTheAccount()
    {
        var handler = new DeleteDiscoveryPreferencesCommandHandler(_currentUser, _service);

        await handler.Handle(new DeleteDiscoveryPreferencesCommand(), CancellationToken.None);

        await _userSettings.Received(1).RemoveAsync(_userId, UserSettingKeys.DiscoveryPreferences, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Default_ShouldBeReadSavedAndRemoved()
    {
        SetDefault(Preferences((DiscoveryRowKinds.Trakt, false)));

        var read = await new GetDefaultDiscoveryPreferencesQueryHandler(_service)
            .Handle(new GetDefaultDiscoveryPreferencesQuery(), CancellationToken.None);
        await new UpdateDefaultDiscoveryPreferencesCommandHandler(_service).Handle(
            new UpdateDefaultDiscoveryPreferencesCommand { Preferences = Preferences((DiscoveryRowKinds.Trending, false)) },
            CancellationToken.None);
        await new DeleteDefaultDiscoveryPreferencesCommandHandler(_service)
            .Handle(new DeleteDefaultDiscoveryPreferencesCommand(), CancellationToken.None);

        read.Rows[0].Kind.Should().Be(DiscoveryRowKinds.Trakt);
        await _serverSettings.Received(1).SetAsync(
            ServerSettingKeys.DiscoveryPreferences,
            Arg.Is<string>(json => Saved(json).Rows[0].Kind == DiscoveryRowKinds.Trending),
            Arg.Any<CancellationToken>());
        await _serverSettings.Received(1).RemoveAsync(ServerSettingKeys.DiscoveryPreferences, Arg.Any<CancellationToken>());
    }

    [Test]
    public void Validator_ShouldRefuseAKindThatDoesNotExist()
    {
        var validator = new UpdateDiscoveryPreferencesCommandValidator();

        validator.TestValidate(new UpdateDiscoveryPreferencesCommand { Preferences = Preferences(("Unknown", true)) })
            .IsValid.Should().BeFalse();
        validator.TestValidate(new UpdateDiscoveryPreferencesCommand { Preferences = Preferences((DiscoveryRowKinds.Trakt, true)) })
            .IsValid.Should().BeTrue();
        new UpdateDefaultDiscoveryPreferencesCommandValidator()
            .TestValidate(new UpdateDefaultDiscoveryPreferencesCommand { Preferences = Preferences(("Unknown", true)) })
            .IsValid.Should().BeFalse();
    }

    private static DiscoveryPreferencesDto Saved(string json) => JsonSerializer.Deserialize<DiscoveryPreferencesDto>(json)!;
}
