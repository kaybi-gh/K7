using System.Text.Json;
using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.Serialization;
using K7.Shared.Dtos;
using K7.Shared.Enums;
using K7.Shared.Json;
using K7.Shared.Theming;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class ServerInfoJsonTests
{
    [Test]
    public void TryParse_ShouldReadServerAnswer_WhenAppearanceDefaultsAreSet()
    {
        var json = JsonSerializer.Serialize(CustomizedInfo(), K7JsonSerializerOptions.CreateDefault());

        json.Should().Contain("\"textSize\":\"Default\"");
        ShouldMatchCustomizedInfo(ServerInfoJson.TryParse(json));
    }

    [Test]
    public void TryParse_ShouldReadStoredCopy_WhenAppearanceDefaultsAreSet()
    {
        var json = JsonSerializer.Serialize(CustomizedInfo(), ClientJsonContext.Default.ServerInfoDto);

        ShouldMatchCustomizedInfo(ServerInfoJson.TryParse(json));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("null")]
    [TestCase("<!DOCTYPE html><html></html>")]
    public void TryParse_ShouldBeNull_WhenNotServerInfo(string? json) =>
        ServerInfoJson.TryParse(json).Should().BeNull();

    private static ServerInfoDto CustomizedInfo() => new()
    {
        GuestEnabled = true,
        DefaultSkins = new AppearanceSettingsDto { MediaPageHideSimilar = true },
        DefaultCards = new MediaCardPreferencesDto
        {
            Default = new MediaCardStyleDto { Details = [CardDetailField.Year] }
        }
    };

    private static void ShouldMatchCustomizedInfo(ServerInfoDto? info)
    {
        info.Should().NotBeNull();
        info!.GuestEnabled.Should().BeTrue();
        info.DefaultSkins!.MediaPageHideSimilar.Should().BeTrue();
        info.DefaultCards!.Default.Details.Should().Equal(CardDetailField.Year);
    }
}
