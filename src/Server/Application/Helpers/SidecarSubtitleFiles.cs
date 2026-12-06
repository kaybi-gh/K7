using System.Collections.Frozen;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Metadatas.Files.Tracks;
using K7.Server.Domain.Enums;
using K7.Shared;

namespace K7.Server.Application.Helpers;

/// <summary>
/// Subtitle files stored next to a video in the library folder: <c>Movie (2020).srt</c>,
/// <c>Movie (2020).fr.srt</c>, <c>Movie (2020).en.forced.vtt</c>... They are read, never written.
/// </summary>
public static class SidecarSubtitleFiles
{
    /// <summary>
    /// Number of indexes available to the external tracks of one video.
    /// </summary>
    private const int ExternalIndexRange = 9000;

    /// <summary>
    /// Text formats only: an image format (.sup, .sub + .idx) cannot be served as WebVTT.
    /// Values are the codec names ffprobe gives the same formats inside a container.
    /// </summary>
    private static readonly FrozenDictionary<string, string> CodecsByExtension =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".srt"] = "subrip",
            [".vtt"] = "webvtt",
            [".ass"] = "ass",
            [".ssa"] = "ssa"
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    public static bool IsSubtitleFile(string path) =>
        CodecsByExtension.ContainsKey(Path.GetExtension(path));

    /// <summary>
    /// Sidecar subtitle files of every video found in <paramref name="filePaths"/>, keyed by
    /// video path. A subtitle file belongs to the video of its folder whose name it starts
    /// with: <c>Movie.fr.srt</c> goes to <c>Movie.mkv</c>, and to <c>Movie.fr.mkv</c> instead
    /// when that file exists. Videos without sidecar are absent from the result.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Match(IEnumerable<string> filePaths)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

        var subtitlesByDirectory = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var videosByDirectory = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in filePaths)
        {
            var extension = Path.GetExtension(path);
            var target = CodecsByExtension.ContainsKey(extension)
                ? subtitlesByDirectory
                : Constants.VideoFileExtensions.Contains(extension, StringComparer.OrdinalIgnoreCase)
                    ? videosByDirectory
                    : null;
            if (target is null)
                continue;

            var directory = Path.GetDirectoryName(path) ?? string.Empty;
            if (!target.TryGetValue(directory, out var paths))
                target[directory] = paths = [];
            paths.Add(path);
        }

        foreach (var (directory, subtitles) in subtitlesByDirectory)
        {
            if (!videosByDirectory.TryGetValue(directory, out var videos))
                continue;

            var matches = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var subtitle in subtitles)
            {
                var subtitleName = Path.GetFileNameWithoutExtension(subtitle);
                var owners = videos
                    .Where(video => BelongsTo(subtitleName, Path.GetFileNameWithoutExtension(video)))
                    .GroupBy(video => Path.GetFileNameWithoutExtension(video).Length)
                    .MaxBy(group => group.Key);
                if (owners is null)
                    continue;

                foreach (var video in owners)
                {
                    if (!matches.TryGetValue(video, out var sidecars))
                        matches[video] = sidecars = [];
                    sidecars.Add(subtitle);
                }
            }

            foreach (var (video, sidecars) in matches)
            {
                sidecars.Sort(StringComparer.OrdinalIgnoreCase);
                result[video] = sidecars;
            }
        }

        return result;
    }

    /// <summary>
    /// Lists the folder of <paramref name="videoPath"/> and returns its sidecar subtitle files.
    /// </summary>
    public static IReadOnlyList<string> FindFor(string videoPath)
    {
        var directory = Path.GetDirectoryName(videoPath);
        if (string.IsNullOrEmpty(directory))
            return [];

        return Match(Directory.EnumerateFiles(directory)).TryGetValue(videoPath, out var sidecars)
            ? sidecars
            : [];
    }

    /// <summary>
    /// Builds the tracks of the sidecar files of a video. Language and flags are read from
    /// the part of the file name that follows the video name.
    /// </summary>
    public static List<SubtitleFileTrack> BuildTracks(string videoPath, IEnumerable<string> sidecarPaths)
    {
        var videoName = Path.GetFileNameWithoutExtension(videoPath);
        var usedIndexes = new HashSet<int>();
        var tracks = new List<SubtitleFileTrack>();

        foreach (var sidecarPath in sidecarPaths.Order(StringComparer.OrdinalIgnoreCase))
        {
            if (!CodecsByExtension.TryGetValue(Path.GetExtension(sidecarPath), out var codec))
                continue;

            var fileName = Path.GetFileName(sidecarPath);
            var suffix = fileName.Length > videoName.Length ? fileName[videoName.Length..] : fileName;
            var tags = ParseTags(Path.GetFileNameWithoutExtension(suffix));

            tracks.Add(new SubtitleFileTrack
            {
                Index = AllocateIndex(suffix, usedIndexes),
                Source = SubtitleTrackSource.Sidecar,
                ExternalPath = sidecarPath,
                Codec = codec,
                IsTextBased = true,
                Language = LanguageNormalizer.ResolveSubtitleLanguage(tags.Language, tags.Title),
                Name = AudioTrackDisplayHelper.ResolveStoredName(tags.Title, tags.Language),
                IsForced = tags.IsForced,
                IsHearingImpaired = tags.IsHearingImpaired
            });
        }

        return tracks;
    }

    private static bool BelongsTo(string subtitleName, string videoName) =>
        subtitleName.StartsWith(videoName, StringComparison.OrdinalIgnoreCase)
        && (subtitleName.Length == videoName.Length || subtitleName[videoName.Length] == '.');

    private static (string? Language, string? Title, bool IsForced, bool IsHearingImpaired) ParseTags(string suffix)
    {
        string? language = null;
        var isForced = false;
        var isHearingImpaired = false;
        var titleParts = new List<string>();

        foreach (var tag in suffix.Split(['.', ' ', '_'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // Not a title. Track selection follows the user preferences, not this tag.
            if (tag.Equals("default", StringComparison.OrdinalIgnoreCase))
                continue;

            if (tag.Equals("forced", StringComparison.OrdinalIgnoreCase))
            {
                isForced = true;
            }
            else if (tag.Equals("sdh", StringComparison.OrdinalIgnoreCase)
                || tag.Equals("cc", StringComparison.OrdinalIgnoreCase)
                // "hi" is Hindi on its own, hearing impaired once a language is known (Movie.en.hi.srt).
                || (language is not null && tag.Equals("hi", StringComparison.OrdinalIgnoreCase)))
            {
                isHearingImpaired = true;
            }
            else if (language is null && TryGetLanguage(tag) is { } tagLanguage)
            {
                language = tagLanguage;
            }
            else
            {
                titleParts.Add(tag);
            }
        }

        return (language, titleParts.Count > 0 ? string.Join(' ', titleParts) : null, isForced, isHearingImpaired);
    }

    private static string? TryGetLanguage(string tag)
    {
        // pt-BR, zh-Hans: the region or script does not change the language of the track.
        var primary = tag.Split('-')[0];
        var normalized = LanguageNormalizer.NormalizeToIso6391(primary);
        return normalized is not null && !LanguageNormalizer.IsUndetermined(normalized) ? primary : null;
    }

    /// <summary>
    /// Index derived from the name suffix rather than from the position among the sidecars:
    /// adding or removing another subtitle file must not renumber this track, since the cached
    /// WebVTT and the track a user last picked are both keyed by index.
    /// </summary>
    private static int AllocateIndex(string suffix, HashSet<int> usedIndexes)
    {
        // FNV-1a: string.GetHashCode changes from one process to the next.
        var hash = 2166136261;
        foreach (var character in suffix.ToLowerInvariant())
        {
            hash ^= character;
            hash *= 16777619;
        }

        var offset = (int)(hash % ExternalIndexRange);
        while (!usedIndexes.Add(SubtitleFileTrack.ExternalIndexBase + offset))
            offset = (offset + 1) % ExternalIndexRange;

        return SubtitleFileTrack.ExternalIndexBase + offset;
    }
}
