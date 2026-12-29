using K7.Server.Application.Common.Configuration;
using K7.Server.Application.Services;
using K7.Shared.Dtos;

namespace K7.Server.Application.UnitTests.Services;

public class K7FilesMeterTests
{
    private string _root = null!;

    [SetUp]
    public void SetUp() => _root = Directory.CreateTempSubdirectory("k7-files-meter").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_root, recursive: true);

    [Test]
    public void Measure_ShouldSetApartTheKindsOfFiles()
    {
        var paths = new PathsConfiguration
        {
            Metadatas = Path.Combine(_root, "metadatas"),
            Transcoding = Path.Combine(_root, "transcoding"),
            Logs = Path.Combine(_root, "missing")
        };
        Write(100, "metadatas", "medias", "a", "poster.webp");
        Write(20, "metadatas", "persons", "b", "photo.jpg");
        Write(30, "metadatas", "medias", "a", "theme.mp3");
        Write(40, "metadatas", "indexed-files", "c", "thumbnails.jpg");
        Write(5, "metadatas", "indexed-files", "c", "subtitles", "0.vtt");
        Write(60, "transcoding", "job", "0.m4s");

        var sizes = K7FilesMeter.Measure(paths);

        sizes.Should().BeEquivalentTo(
        [
            new K7FilesSize(DiskUsageFileKind.Pictures, paths.Metadatas, 120),
            new K7FilesSize(DiskUsageFileKind.ThemeSongs, paths.Metadatas, 30),
            new K7FilesSize(DiskUsageFileKind.SeekbarThumbnails, paths.Metadatas, 40),
            new K7FilesSize(DiskUsageFileKind.Subtitles, paths.Metadatas, 5),
            new K7FilesSize(DiskUsageFileKind.Transcoding, paths.Transcoding, 60)
        ]);
    }

    private void Write(int bytes, params string[] path)
    {
        var file = Path.Combine([_root, .. path]);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, new byte[bytes]);
    }
}
