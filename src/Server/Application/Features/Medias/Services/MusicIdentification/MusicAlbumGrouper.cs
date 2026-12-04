using K7.Server.Application.Helpers;

namespace K7.Server.Application.Features.Medias.Services.MusicIdentification;

/// <summary>
/// Groups audio files into albums. The unit is the folder (disc subfolders folded in), not the
/// tags: a missing album-artist tag or a "feat." on one track must not shatter an album.
/// A folder is only split on strong evidence, and the result is deterministic: the same files
/// always give the same groups in the same order.
/// </summary>
public static class MusicAlbumGrouper
{
    public const string VariousArtists = "Various Artists";

    /// <summary>Share of tracks one artist needs to be the album artist without an explicit tag.</summary>
    private const double DominantArtistShare = 0.6;

    /// <summary>Below this album similarity, tags and folder are considered to disagree.</summary>
    private const double DisagreementSimilarity = 0.4;

    public static IReadOnlyList<MusicAlbumGroup> Group(IEnumerable<MusicFileEvidence> files)
    {
        var groups = new List<MusicAlbumGroup>();

        foreach (var directory in files
                     .GroupBy(f => f.AlbumDirectory, StringComparer.OrdinalIgnoreCase)
                     .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            var directoryFiles = directory
                .OrderBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var clusters = Split(directoryFiles);
            var wasSplit = clusters.Count > 1;

            foreach (var cluster in clusters)
                groups.Add(new MusicAlbumGroup(cluster, BuildEvidence(cluster, wasSplit)));
        }

        return groups;
    }

    /// <summary>
    /// Builds the consensus of files already known to form one album.
    /// </summary>
    /// <param name="files">Files of one album.</param>
    /// <param name="folderIsShared">
    /// True when the folder holds several albums: its name then describes none of them, so it is
    /// not compared with the tags.
    /// </param>
    public static MusicAlbumLocalEvidence BuildEvidence(
        IReadOnlyList<MusicFileEvidence> files,
        bool folderIsShared = false)
    {
        var tagAlbum = PickAlbumName(files);
        var folderAlbum = Plurality(files.Select(f => f.PathAlbum));
        var folderArtist = Plurality(files.Select(f => f.PathArtist));
        var tagAlbumArtist = Plurality(files.Select(f => f.TagAlbumArtist));

        var tagDerivedArtist = tagAlbumArtist ?? DeriveAlbumArtist(files);
        var albumArtist = tagDerivedArtist ?? folderArtist;
        var tagYear = PluralityYear(files.Select(f => f.TagYear));
        var isCompilation = string.Equals(albumArtist, VariousArtists, StringComparison.OrdinalIgnoreCase);

        var atRoot = files.Count > 0 && files.All(f => f.IsAtLibraryRoot);
        var disagree = !folderIsShared
            && !atRoot
            && tagAlbum is not null
            && folderAlbum is not null
            && MusicTextSimilarity.Similarity(tagAlbum, folderAlbum) < DisagreementSimilarity
            && !FolderNameCarriesAlbum(folderAlbum, tagAlbum);

        var tracks = files
            .OrderBy(f => MusicAlbumTrackMatchHelper.NormalizeDisc(f.DiscNumber))
            .ThenBy(f => f.TrackNumber ?? int.MaxValue)
            .ThenBy(f => f.Path, StringComparer.OrdinalIgnoreCase)
            .Select(f => new MusicLocalTrack(f.Title, f.DiscNumber, f.TrackNumber, f.Duration, f.Path))
            .ToList();

        return new MusicAlbumLocalEvidence
        {
            AlbumName = tagAlbum ?? folderAlbum,
            AlbumArtist = albumArtist,
            Year = tagYear ?? PluralityYear(files.Select(f => f.PathYear)),
            IsCompilation = isCompilation,
            TagAlbum = tagAlbum,
            TagAlbumArtist = tagAlbumArtist,
            TagDerivedAlbumArtist = tagDerivedArtist,
            TagYear = tagYear,
            FolderAlbum = folderAlbum,
            FolderArtist = folderArtist,
            TagsAndFolderDisagree = disagree,
            MusicBrainzReleaseId = Plurality(files.Select(f => f.MusicBrainzReleaseId)),
            MusicBrainzReleaseGroupId = Plurality(files.Select(f => f.MusicBrainzReleaseGroupId)),
            MusicBrainzAlbumArtistId = Plurality(files.Select(f => f.MusicBrainzAlbumArtistId))
                ?? SharedValue(files.Select(f => f.MusicBrainzArtistId)),
            Tracks = tracks,
            DiscCount = Math.Max(
                1,
                files.Select(f => MusicAlbumTrackMatchHelper.NormalizeDisc(f.DiscNumber)).Distinct().Count())
        };
    }

    private static List<List<MusicFileEvidence>> Split(List<MusicFileEvidence> files)
    {
        if (files.Count <= 1)
            return [files];

        // Files dropped in the library root share no album folder: only tags can group them.
        if (files.All(f => f.IsAtLibraryRoot))
            return SplitByKey(files, RootKey, attachUnkeyedToLargest: false);

        // Two embedded release ids in one folder are two albums, whatever the names say.
        var releaseIds = files
            .Select(ReleaseKey)
            .Where(static id => id is not null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        if (releaseIds >= 2)
            return SplitByKey(files, ReleaseKey, attachUnkeyedToLargest: true);

        var albumKeys = files
            .Select(AlbumKey)
            .Where(static key => key is not null)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (albumKeys.Count < 2)
            return [files];

        return LooksLikeSeveralAlbums(files, albumKeys.Count)
            ? SplitByKey(files, AlbumKey, attachUnkeyedToLargest: true)
            : [files];
    }

    /// <summary>
    /// Different album tags alone do not split a folder (inconsistent tagging is common).
    /// It takes two tracks claiming the same disc+track slot under different albums, or a
    /// folder with no numbering and no dominant album (a dump of singles).
    /// </summary>
    private static bool LooksLikeSeveralAlbums(List<MusicFileEvidence> files, int albumKeyCount)
    {
        var collisions = files
            .Where(f => f.TrackNumber is not null && AlbumKey(f) is not null)
            .GroupBy(f => (Disc: MusicAlbumTrackMatchHelper.NormalizeDisc(f.DiscNumber), Track: f.TrackNumber!.Value))
            .Count(slot => slot.Select(f => AlbumKey(f)!).Distinct(StringComparer.Ordinal).Count() > 1);
        if (collisions >= 2)
            return true;

        if (files.Any(f => f.TrackNumber is not null) || albumKeyCount < 3)
            return false;

        var largest = files
            .Where(f => AlbumKey(f) is not null)
            .GroupBy(f => AlbumKey(f)!, StringComparer.Ordinal)
            .Max(g => g.Count());
        return largest * 2 < files.Count;
    }

    private static List<List<MusicFileEvidence>> SplitByKey(
        List<MusicFileEvidence> files,
        Func<MusicFileEvidence, string?> keySelector,
        bool attachUnkeyedToLargest)
    {
        var keyed = files
            .Where(f => keySelector(f) is not null)
            .GroupBy(f => keySelector(f)!, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.ToList())
            .ToList();

        var unkeyed = files.Where(f => keySelector(f) is null).ToList();
        if (unkeyed.Count == 0)
            return keyed;

        if (keyed.Count == 0 || !attachUnkeyedToLargest)
        {
            keyed.Add(unkeyed);
            return keyed;
        }

        // Stable pick: largest cluster, first in key order on a tie.
        var target = keyed.OrderByDescending(c => c.Count).First();
        target.AddRange(unkeyed);
        target.Sort((a, b) => string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase));
        return keyed;
    }

    private static string? AlbumKey(MusicFileEvidence file)
    {
        var key = MusicTextSimilarity.NormalizeStripped(file.TagAlbum);
        return key.Length > 0 ? key : null;
    }

    /// <summary>
    /// Without an album folder, two artists may share an album name ("Greatest Hits"):
    /// the main artist takes part in the key.
    /// </summary>
    private static string? RootKey(MusicFileEvidence file)
    {
        var album = AlbumKey(file);
        if (album is null)
            return null;

        var artist = file.TagAlbumArtist
            ?? MusicArtistNameNormalizer.PrimaryArtist(file.TagArtists.FirstOrDefault());
        return $"{album}|{MusicTextSimilarity.Normalize(artist)}";
    }

    private static string? ReleaseKey(MusicFileEvidence file) =>
        file.MusicBrainzReleaseGroupId ?? file.MusicBrainzReleaseId;

    /// <summary>
    /// Album name by vote: the most common name once editions and disc markers are ignored,
    /// then its most common spelling (shortest on a tie, so "Album" beats "Album (Disc 2)").
    /// </summary>
    private static string? PickAlbumName(IReadOnlyList<MusicFileEvidence> files)
    {
        var family = files
            .Where(f => f.TagAlbum is not null && AlbumKey(f) is not null)
            .GroupBy(f => AlbumKey(f)!, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .FirstOrDefault();

        return family?
            .GroupBy(f => f.TagAlbum!, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key.Length)
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .First()
            .Key;
    }

    /// <summary>
    /// Album artist when no file carries the tag: the main artist shared by most tracks
    /// (featured artists ignored), or "Various Artists" for a real mix.
    /// </summary>
    private static string? DeriveAlbumArtist(IReadOnlyList<MusicFileEvidence> files)
    {
        var primaries = files
            .Select(f => MusicArtistNameNormalizer.PrimaryArtist(f.TagArtists.FirstOrDefault()))
            .Where(static a => a is not null)
            .Select(static a => a!)
            .ToList();
        if (primaries.Count == 0)
            return null;

        var ranked = primaries
            .GroupBy(MusicTextSimilarity.Normalize, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .ToList();

        var top = ranked[0];
        var topName = top
            .GroupBy(a => a, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .First()
            .Key;

        if (ranked.Count == 1)
            return topName;

        var flaggedCompilation = files.Count(f => f.IsCompilation) * 2 > files.Count;
        if (flaggedCompilation)
            return VariousArtists;

        if ((double)top.Count() / primaries.Count >= DominantArtistShare)
            return topName;

        return ranked.Count >= 3 ? VariousArtists : topName;
    }

    /// <summary>
    /// "Artist - Album (2004)" as a folder name still names the album: not a disagreement.
    /// </summary>
    private static bool FolderNameCarriesAlbum(string folderAlbum, string tagAlbum)
    {
        var folder = MusicTextSimilarity.Normalize(folderAlbum);
        var album = MusicTextSimilarity.NormalizeStripped(tagAlbum);
        return album.Length >= 3 && folder.Contains(album, StringComparison.Ordinal);
    }

    private static string? Plurality(IEnumerable<string?> values) =>
        values
            .Where(static v => !string.IsNullOrWhiteSpace(v))
            .Select(static v => v!.Trim())
            .GroupBy(MusicTextSimilarity.Normalize, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .FirstOrDefault()?
            .GroupBy(v => v, StringComparer.Ordinal)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .First()
            .Key;

    private static int? PluralityYear(IEnumerable<int?> years) =>
        years
            .Where(static y => y is > 0)
            .GroupBy(static y => y!.Value)
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key)
            .Select(g => (int?)g.Key)
            .FirstOrDefault();

    private static string? SharedValue(IEnumerable<string?> values)
    {
        var distinct = values
            .Where(static v => !string.IsNullOrWhiteSpace(v))
            .Select(static v => v!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(2)
            .ToList();
        return distinct.Count == 1 ? distinct[0] : null;
    }
}
