using K7.Server.Application.Common.Models;
using K7.Server.Application.Features.IndexedFiles.Queries.GetHlsSubtitleStreamSegment;
using K7.Server.Application.Helpers;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.IndexedFiles.Queries;

[TestFixture]
public class GetHlsSubtitleStreamSegmentQueryHandlerTests : HlsSubtitleStreamHandlerTestBase
{
    private GetHlsSubtitleStreamSegmentQueryHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _handler = new GetHlsSubtitleStreamSegmentQueryHandler(
            Context,
            AccessGuard,
            Transcoder,
            NullLogger<GetHlsSubtitleStreamSegmentQueryHandler>.Instance,
            Paths);
    }

    [Test]
    public async Task Handle_ShouldReturnTheCuesOfTheSegment_WhenEmbeddedTrackIsCached()
    {
        var cachePath = HlsSubtitleVttExtractor.GetCachePath(TranscodeDir, IndexedFileId, EmbeddedTrackIndex);
        Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
        await File.WriteAllTextAsync(cachePath, Vtt);

        var result = await HandleAsync(EmbeddedTrackIndex, segmentNumber: 1);

        var text = result.Should().BeOfType<TextHttpContentResult>().Subject;
        text.StatusCode.Should().Be(200);
        text.Content.Should().Contain("Second").And.NotContain("First");
        await Transcoder.DidNotReceiveWithAnyArgs().ExtractSubtitleAsVttAsync(default!, default, default!, default);
    }

    [Test]
    public async Task Handle_ShouldReturn503AndExtractFromTheVideo_WhenEmbeddedTrackIsNotCached()
    {
        var result = await HandleAsync(EmbeddedTrackIndex, segmentNumber: 0);

        result.Should().BeOfType<TextHttpContentResult>().Which.StatusCode.Should().Be(503);
        var cachePath = HlsSubtitleVttExtractor.GetCachePath(TranscodeDir, IndexedFileId, EmbeddedTrackIndex);
        await WaitUntilAsync(() => HlsSubtitleVttExtractor.IsReady(cachePath));
        await Transcoder.Received(1).ExtractSubtitleAsVttAsync(
            MediaFilePath, EmbeddedTrackIndex, Arg.Any<string>(), Arg.Any<CancellationToken>());
        await Transcoder.Received().ExtractSubtitleWindowAsVttAsync(
            MediaFilePath, EmbeddedTrackIndex, Arg.Any<TimeSpan>(), Arg.Any<TimeSpan>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task Handle_ShouldConvertTheSubtitleFileInTheRequest_WhenTrackIsExternal()
    {
        var result = await HandleAsync(ExternalTrackIndex, segmentNumber: 0);

        var text = result.Should().BeOfType<TextHttpContentResult>().Subject;
        text.StatusCode.Should().Be(200);
        text.Content.Should().Contain("First").And.NotContain("Second");
        await Transcoder.Received(1).ExtractSubtitleAsVttAsync(
            SidecarPath, 0, Arg.Any<string>(), Arg.Any<CancellationToken>());
        // The index of an external track is not a stream of the video.
        await Transcoder.DidNotReceive().ExtractSubtitleAsVttAsync(
            MediaFilePath, Arg.Any<int>(), Arg.Any<string>(), Arg.Any<CancellationToken>());
        await Transcoder.DidNotReceiveWithAnyArgs()
            .ExtractSubtitleWindowAsVttAsync(default!, default, default, default, default!, default);
    }

    [Test]
    public async Task Handle_ShouldReturn404_WhenTheSubtitleFileOfAnExternalTrackIsGone()
    {
        File.Delete(SidecarPath);

        var result = await HandleAsync(ExternalTrackIndex, segmentNumber: 0);

        result.Should().BeOfType<EmptyHttpContentResult>().Which.StatusCode.Should().Be(404);
        await Transcoder.DidNotReceiveWithAnyArgs().ExtractSubtitleAsVttAsync(default!, default, default!, default);
    }

    private Task<HttpContentResult> HandleAsync(int trackIndex, int segmentNumber) =>
        _handler.Handle(
            new GetHlsSubtitleStreamSegmentQuery(IndexedFileId, trackIndex, segmentNumber, Guid.NewGuid()),
            CancellationToken.None);
}
