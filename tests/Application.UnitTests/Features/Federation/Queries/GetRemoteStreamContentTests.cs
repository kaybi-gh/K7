using K7.Server.Application.Features.Federation.Queries.GetRemoteStreamContent;

namespace K7.Server.Application.UnitTests.Features.Federation.Queries;

public class GetRemoteStreamContentTests
{
    [TestCase("direct-stream", "", false)]
    [TestCase("hls-stream/audio/1/0.m4s", "?TranscodingAudioCodec=aac", false)]
    [TestCase("hls-stream/video/original/0.m4s", "?streamSessionId=1", false)]
    [TestCase("hls-stream/video/original/0.m4s", "?TranscodingVideoCodec=h264", true)]
    [TestCase("hls-stream/video/original/0.m4s", "?SubtitleBurnInStreamIndex=2", true)]
    [TestCase("hls-stream/video/720p/0.m4s", "", true)]
    public void AsksForVideoEncode_ShouldSpotEncodes(string path, string queryString, bool expected) =>
        GetRemoteStreamContentQueryHandler.AsksForVideoEncode(path, queryString).Should().Be(expected);
}
