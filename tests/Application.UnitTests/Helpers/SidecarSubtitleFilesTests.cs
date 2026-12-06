using K7.Server.Application.Helpers;
using K7.Server.Domain.Entities.Metadatas.Files.Tracks;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.UnitTests.Helpers;

[TestFixture]
public class SidecarSubtitleFilesTests
{
    private static readonly string Folder = Path.Combine(Path.GetTempPath(), "movies", "Movie (2020)");

    private static string InFolder(string fileName) => Path.Combine(Folder, fileName);

    [Test]
    public void Match_ShouldAttachSubtitles_WhenNamedAfterTheVideo()
    {
        var matches = SidecarSubtitleFiles.Match(
        [
            InFolder("Movie (2020).mkv"),
            InFolder("Movie (2020).vtt"),
            InFolder("Movie (2020).fr.srt"),
            InFolder("Movie (2020).EN.forced.ASS"),
            InFolder("Other.srt"),
            InFolder("Movie (2020) extras.srt"),
            InFolder("Movie (2020).nfo")
        ]);

        matches.Should().ContainKey(InFolder("Movie (2020).mkv"))
            .WhoseValue.Should().BeEquivalentTo(
            [
                InFolder("Movie (2020).vtt"),
                InFolder("Movie (2020).fr.srt"),
                InFolder("Movie (2020).EN.forced.ASS")
            ]);
        matches.Should().HaveCount(1);
    }

    [Test]
    public void Match_ShouldPreferTheLongestVideoName_WhenSeveralVideosMatch()
    {
        var matches = SidecarSubtitleFiles.Match(
        [
            InFolder("Show.S01E01.mkv"),
            InFolder("Show.S01E01.part2.mkv"),
            InFolder("Show.S01E01.fr.srt"),
            InFolder("Show.S01E01.part2.fr.srt")
        ]);

        matches[InFolder("Show.S01E01.mkv")].Should().Equal(InFolder("Show.S01E01.fr.srt"));
        matches[InFolder("Show.S01E01.part2.mkv")].Should().Equal(InFolder("Show.S01E01.part2.fr.srt"));
    }

    [Test]
    public void Match_ShouldIgnoreSubtitles_WhenInAnotherFolder()
    {
        var matches = SidecarSubtitleFiles.Match(
        [
            InFolder("Movie (2020).mkv"),
            Path.Combine(Folder, "Subs", "Movie (2020).fr.srt")
        ]);

        matches.Should().BeEmpty();
    }

    [Test]
    public void Match_ShouldIgnoreImageSubtitleFormats()
    {
        var matches = SidecarSubtitleFiles.Match(
        [
            InFolder("Movie (2020).mkv"),
            InFolder("Movie (2020).sup"),
            InFolder("Movie (2020).sub"),
            InFolder("Movie (2020).idx")
        ]);

        matches.Should().BeEmpty();
    }

    [Test]
    public void BuildTracks_ShouldReadLanguageAndFlags_FromTheNameSuffix()
    {
        var video = InFolder("Movie (2020).mkv");

        var tracks = SidecarSubtitleFiles.BuildTracks(video,
        [
            InFolder("Movie (2020).vtt"),
            InFolder("Movie (2020).fre.forced.srt"),
            InFolder("Movie (2020).en.hi.srt"),
            InFolder("Movie (2020).pt-BR.sdh.ass"),
            InFolder("Movie (2020).hi.srt"),
            InFolder("Movie (2020).en.Commentary.srt")
        ]);

        tracks.Should().HaveCount(6);
        tracks.Should().OnlyContain(t => t.Source == SubtitleTrackSource.Sidecar && t.IsExternal && t.IsTextBased && !t.IsDefault);

        var plain = tracks.Single(t => t.ExternalPath == InFolder("Movie (2020).vtt"));
        plain.Codec.Should().Be("webvtt");
        plain.Language.Should().Be("und");
        plain.IsForced.Should().BeFalse();

        var forced = tracks.Single(t => t.ExternalPath == InFolder("Movie (2020).fre.forced.srt"));
        forced.Codec.Should().Be("subrip");
        forced.Language.Should().Be("fr");
        forced.IsForced.Should().BeTrue();

        var hearingImpaired = tracks.Single(t => t.ExternalPath == InFolder("Movie (2020).en.hi.srt"));
        hearingImpaired.Language.Should().Be("en");
        hearingImpaired.IsHearingImpaired.Should().BeTrue();

        var regional = tracks.Single(t => t.ExternalPath == InFolder("Movie (2020).pt-BR.sdh.ass"));
        regional.Codec.Should().Be("ass");
        regional.Language.Should().Be("pt");
        regional.IsHearingImpaired.Should().BeTrue();

        var hindi = tracks.Single(t => t.ExternalPath == InFolder("Movie (2020).hi.srt"));
        hindi.Language.Should().Be("hi");
        hindi.IsHearingImpaired.Should().BeFalse();

        var commentary = tracks.Single(t => t.ExternalPath == InFolder("Movie (2020).en.Commentary.srt"));
        commentary.Language.Should().Be("en");
        commentary.Name.Should().Be("Commentary");
    }

    [Test]
    public void BuildTracks_ShouldKeepTheIndexOfATrack_WhenAnotherSubtitleFileIsAdded()
    {
        var video = InFolder("Movie (2020).mkv");
        var french = InFolder("Movie (2020).fr.srt");

        var before = SidecarSubtitleFiles.BuildTracks(video, [french]);
        var after = SidecarSubtitleFiles.BuildTracks(video,
        [
            InFolder("Movie (2020).de.srt"),
            InFolder("Movie (2020).en.srt"),
            french
        ]);

        var index = before.Single().Index;
        index.Should().BeGreaterThanOrEqualTo(SubtitleFileTrack.ExternalIndexBase);
        after.Single(t => t.ExternalPath == french).Index.Should().Be(index);
        after.Select(t => t.Index).Should().OnlyHaveUniqueItems();
    }

    [Test]
    public void BuildTracks_ShouldKeepTheIndexOfATrack_WhenVideoAndSubtitleAreRenamedTogether()
    {
        var before = SidecarSubtitleFiles.BuildTracks(InFolder("Movie.mkv"), [InFolder("Movie.fr.srt")]);
        var after = SidecarSubtitleFiles.BuildTracks(InFolder("Movie (2020).mkv"), [InFolder("Movie (2020).fr.srt")]);

        after.Single().Index.Should().Be(before.Single().Index);
    }

    [Test]
    public void FindFor_ShouldListTheFolderOfTheVideo()
    {
        var folder = Path.Combine(Path.GetTempPath(), "k7-sidecar-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var video = Path.Combine(folder, "Movie.mkv");
            File.WriteAllBytes(video, [0x00]);
            File.WriteAllText(Path.Combine(folder, "Movie.fr.srt"), "");
            File.WriteAllText(Path.Combine(folder, "Unrelated.srt"), "");

            SidecarSubtitleFiles.FindFor(video).Should().Equal(Path.Combine(folder, "Movie.fr.srt"));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
