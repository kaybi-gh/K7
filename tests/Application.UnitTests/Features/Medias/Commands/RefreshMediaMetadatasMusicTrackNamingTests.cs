using K7.Server.Application.Features.Medias.Commands.RefreshMediaMetadatas;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Metadatas.External;

namespace K7.Server.Application.UnitTests.Features.Medias.Commands;

[TestFixture]
public class RefreshMediaMetadatasMusicTrackNamingTests
{
    private static readonly ExternalMusicTrackMetadata[] _release =
    [
        new() { Title = "La femme d'argent", DiscNumber = 1, TrackNumber = 1 },
        new() { Title = "Sexy Boy", DiscNumber = 1, TrackNumber = 2 }
    ];

    [TestCase("Track 02")]
    [TestCase("Piste 2")]
    [TestCase("")]
    public void NameUntitledTracks_ShouldUseReleaseTitle_WhenLocalTitleIsBlankOrPlaceholder(string localTitle)
    {
        var track = new MusicTrack { Title = localTitle, TrackNumber = 2 };

        RefreshMediaMetadatasCommandHandler.NameUntitledTracks([track], _release);

        track.Title.Should().Be("Sexy Boy");
        track.SortTitle.Should().Be("Sexy Boy");
    }

    [Test]
    public void NameUntitledTracks_ShouldKeepLocalTitle_WhenItIsARealTitle()
    {
        var track = new MusicTrack { Title = "Sexy Boy (demo)", TrackNumber = 2 };

        RefreshMediaMetadatasCommandHandler.NameUntitledTracks([track], _release);

        track.Title.Should().Be("Sexy Boy (demo)");
    }

    [Test]
    public void NameUntitledTracks_ShouldKeepPlaceholder_WhenTitleIsLockedOrSlotIsUnknown()
    {
        var locked = new MusicTrack { Title = "Track 02", TrackNumber = 2 };
        locked.LockedFields.Add(nameof(MusicTrack.Title));
        var offRelease = new MusicTrack { Title = "Track 09", TrackNumber = 9 };

        RefreshMediaMetadatasCommandHandler.NameUntitledTracks([locked, offRelease], _release);

        locked.Title.Should().Be("Track 02");
        offRelease.Title.Should().Be("Track 09");
    }

    [Test]
    public void FindShellsOutsideRelease_ShouldReturnFileLessTracksOfAnotherEdition_WhenSlotIsNotOnTheRelease()
    {
        // Left by a deluxe edition: disc 2 does not exist on the standard release.
        var onRelease = new MusicTrack { Title = "Sexy Boy", TrackNumber = 2 };
        var bonus = new MusicTrack { Title = "Bonus", DiscNumber = 2, TrackNumber = 1 };
        var withFile = new MusicTrack { Title = "Hidden Track", TrackNumber = 9 };
        withFile.IndexedFiles.Add(new IndexedFile { LibraryId = Guid.NewGuid(), Path = "/music/09.flac", Name = "09.flac", Extension = ".flac", Hash = 1, Size = 1 });

        var stray = RefreshMediaMetadatasCommandHandler.FindShellsOutsideRelease([onRelease, bonus, withFile], _release);

        stray.Should().Equal(bonus);
    }
}
