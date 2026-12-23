using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Shared;
using K7.Shared.Constants;
using K7.Shared.Dtos;

namespace K7.Clients.ComponentTests.Models;

[TestFixture]
public class DeviceSoundSettingsTests
{
    [Test]
    public void Over_ShouldKeepTheAccountForTheRest_WhenTheDeviceChoseOneSetting()
    {
        var account = new AudioPlayerSettingsDto { EqEnabled = true, EqPresetName = "rock", CrossfadeDuration = 4 };

        var played = new DeviceSoundSettings { LimiterEnabled = false }.Over(account);

        played.LimiterEnabled.Should().BeFalse();
        played.EqEnabled.Should().BeTrue();
        played.EqPresetName.Should().Be("rock");
        played.CrossfadeDuration.Should().Be(4);
        played.EqBands.Should().NotBeSameAs(account.EqBands);
    }

    [Test]
    public void WithChanges_ShouldTakeThePresetWithItsBands_WhenABandMoves()
    {
        var before = new AudioPlayerSettingsDto { EqPresetName = "custom" };
        var after = before with { EqBands = [1, 0, 0, 0, 0, 0, 0, 0, 0, 0], CrossfadeDuration = 8 };

        var sound = new DeviceSoundSettings().WithChanges(before, after);

        sound.EqBands.Should().Equal(after.EqBands);
        sound.Choices.Keys.Should().Equal("eqPresetName");
        sound.Without("eqPresetName").EqBands.Should().BeNull();
    }

    [Test]
    public void WithChanges_ShouldStayAChoice_WhenTheValueGoesBackToTheAccount()
    {
        var account = new AudioPlayerSettingsDto();
        var other = account with { LimiterEnabled = false };

        var sound = new DeviceSoundSettings().WithChanges(account, other).WithChanges(other, account);

        sound.LimiterEnabled.Should().BeTrue();
    }

    [Test]
    public void ToOverrides_ShouldShowTheServerValue_WhenTheAccountHadChosenToo()
    {
        SettingOverrideDto accountChoice = new()
        {
            Section = InheritedSettingsSectionNames.AudioPlayer,
            Name = "loudnessPreampDb",
            Value = 3d,
            Inherited = 1d
        };

        var choice = new DeviceSoundSettings { LoudnessPreampDb = -2 }
            .ToOverrides(new AudioPlayerSettingsDto { LoudnessPreampDb = 3 }, [accountChoice])
            .Should().ContainSingle().Subject;

        choice.Value!.GetValue<double>().Should().Be(-2);
        choice.Inherited!.GetValue<double>().Should().Be(1);
    }

    [Test]
    public void Write_ShouldBeReadBack_AndLeaveNothingWhenEmpty()
    {
        string? stored = null;
        var storage = Substitute.For<IDeviceStorageService>();
        storage.Get(PreferenceKeys.DEVICE_SOUND, Arg.Any<string?>()).Returns(_ => stored);
        storage.When(s => s.Set(PreferenceKeys.DEVICE_SOUND, Arg.Any<string>())).Do(call => stored = call.ArgAt<string>(1));

        new DeviceSoundSettings { EqEnabled = true, EqPresetName = "custom", EqBands = [1.5, 2] }.Write(storage);
        var read = DeviceSoundSettings.Read(storage);
        new DeviceSoundSettings().Write(storage);

        read.EqEnabled.Should().BeTrue();
        read.EqBands.Should().Equal(1.5, 2);
        read.LimiterEnabled.Should().BeNull();
        storage.Received(1).Remove(PreferenceKeys.DEVICE_SOUND);
    }

    [Test]
    public void Read_ShouldBeEmpty_WhenTheStoredTextIsBroken()
    {
        var storage = Substitute.For<IDeviceStorageService>();
        storage.Get(PreferenceKeys.DEVICE_SOUND, Arg.Any<string?>()).Returns("{");

        DeviceSoundSettings.Read(storage).Choices.Should().BeEmpty();
    }
}
