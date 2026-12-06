using K7.Server.Application.Common.Models;
using K7.Server.Application.Features.IndexedFiles.Queries.GetHlsSubtitleStreamIndex;
using K7.Server.Application.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.IndexedFiles.Queries;

[TestFixture]
public class GetHlsSubtitleStreamIndexQueryHandlerTests : HlsSubtitleStreamHandlerTestBase
{
    private GetHlsSubtitleStreamIndexQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _handler = new GetHlsSubtitleStreamIndexQueryHandler(
            Context,
            AccessGuard,
            Transcoder,
            NullLogger<GetHlsSubtitleStreamIndexQueryHandler>.Instance,
            Paths);
    }

    [Test]
    public async Task Handle_ShouldReturnThePlaylistAndStartExtractingFromTheVideo_WhenEmbeddedTrackIsNotCached()
    {
        var result = await HandleAsync(EmbeddedTrackIndex);

        AssertPlaylist(result);
        var cachePath = HlsSubtitleVttExtractor.GetCachePath(TranscodeDir, IndexedFileId, EmbeddedTrackIndex);
        await WaitUntilAsync(() => HlsSubtitleVttExtractor.IsReady(cachePath));
        await Transcoder.Received(1).ExtractSubtitleAsVttAsync(
            MediaFilePath, EmbeddedTrackIndex, Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldReturnThePlaylistWithoutExtractingFromTheVideo_WhenTrackIsExternal()
    {
        var result = await HandleAsync(ExternalTrackIndex);

        AssertPlaylist(result);
        // The index of an external track is not a stream of the video: ffmpeg would fail on it.
        await Task.Delay(100);
        await Transcoder.DidNotReceiveWithAnyArgs().ExtractSubtitleAsVttAsync(default!, default, default!, default);
    }

    private static void AssertPlaylist(HttpContentResult result)
    {
        var text = result.Should().BeOfType<TextHttpContentResult>().Subject;
        text.StatusCode.Should().Be(200);
        text.ContentType.Should().Be("application/vnd.apple.mpegurl");
        // 90 seconds of video in 30 second subtitle segments.
        text.Content.Should().Contain("segments/0.vtt").And.Contain("segments/2.vtt").And.NotContain("segments/3.vtt");
    }

    private Task<HttpContentResult> HandleAsync(int trackIndex) =>
        _handler.Handle(
            new GetHlsSubtitleStreamIndexQuery(IndexedFileId, trackIndex, Guid.NewGuid()),
            CancellationToken.None);
}
