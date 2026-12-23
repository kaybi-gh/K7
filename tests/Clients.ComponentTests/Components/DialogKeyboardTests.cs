using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

/// <summary>The arrows only reach what has the focusable class.</summary>
[TestFixture]
public class DialogKeyboardTests
{
    [Test]
    public void EpisodeSource_ShouldLetTheArrowsReachEachEpisode()
    {
        using var ctx = CreateContext();
        ctx.Services.GetRequiredService<IMediaService>()
            .GetEpisodeMetadataSourceAsync(Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns(new EpisodeMetadataSourceDto
            {
                Candidates = [new() { SeasonNumber = 1, EpisodeNumber = 1 }, new() { SeasonNumber = 1, EpisodeNumber = 2 }]
            });

        var cut = ctx.Render<EpisodeMetadataSourceDialog>(p => p.AddCascadingValue(Substitute.For<IK7DialogInstance>()));

        cut.FindAll("[role=option].focusable").Should().HaveCount(2);
    }

    [Test]
    public void SmartPlaylist_ShouldLetTheArrowsReachEachExample()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<SmartPlaylistDialog>(p => p.AddCascadingValue(Substitute.For<IK7DialogInstance>()));

        cut.FindAll(".ai-smart-playlist-dialog__chip.focusable").Should().HaveCount(3);
    }

    [Test]
    public void IndexedFiles_ShouldLetTheArrowsReachTheIdentificationOfAFile()
    {
        using var ctx = CreateContext();
        var file = new IndexedFileDto { Id = Guid.NewGuid(), LibraryId = Guid.NewGuid(), Name = "Alien.mkv", Extension = ".mkv", Path = "/movies/Alien.mkv", Hash = 1, Size = 1 };
        Guid? identified = null;

        var cut = ctx.Render<IndexedFilesDialog>(p => p
            .AddCascadingValue(Substitute.For<IK7DialogInstance>())
            .Add(d => d.Media, new MovieDto { IndexedFiles = [file] })
            .Add(d => d.OnReIdentifyFile, id => identified = id));
        cut.Find("button.k7-icon-btn.focusable").Click();

        identified.Should().Be(file.Id);
    }

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(Substitute.For<IMediaService>());
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<IFederationService>());
        ctx.Services.AddSingleton(Substitute.For<IAudioPlayerService>());
        ctx.Services.AddSingleton(Substitute.For<IMusicIntelligenceClientService>());
        ctx.Services.AddSingleton(Substitute.For<IServerPreferencesService>());
        return ctx;
    }
}
