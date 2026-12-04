using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using K7.Server.Application.Features.Medias.Services.MusicIdentification;
using K7.Server.Application.Helpers;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Models;

namespace K7.Server.Application.Extensions;

public static class IndexedFileExtensions
{
    public static bool TryIdentifyMovie(this IndexedFile indexedFile, [NotNullWhen(true)] out MediaIdentification? movieIdentification)
    {
        string? title = null;
        string? year = null;

        if (StringParsingHelper.TryApplyRegexes(indexedFile.Name, Regexes.YearExtractionRegexes, false, out var fileYearResult))
        {
            year = fileYearResult?.Output;
            title = fileYearResult?.TrimmedInput;
        }

        if (StringParsingHelper.TryApplyRegexes(fileYearResult?.TrimmedInput, Regexes.TitleCleaningRegexes, true, out var fileTitleResult))
        {
            title = fileTitleResult?.Output ?? fileYearResult?.TrimmedInput;
        }

        if (string.IsNullOrEmpty(title) && !string.IsNullOrEmpty(indexedFile.ParentDirectory))
        {
            if (StringParsingHelper.TryApplyRegexes(indexedFile.ParentDirectory, Regexes.YearExtractionRegexes, false, out var parentDirectoryYearResult))
            {
                year = parentDirectoryYearResult?.Output;
                title = parentDirectoryYearResult?.TrimmedInput;
            }

            if (StringParsingHelper.TryApplyRegexes(parentDirectoryYearResult?.TrimmedInput, Regexes.TitleCleaningRegexes, true, out var parentDirectoryTitleResult))
            {
                title = parentDirectoryTitleResult?.Output ?? parentDirectoryYearResult?.TrimmedInput;
            }
        }

        if (!string.IsNullOrEmpty(title))
        {
            movieIdentification = new MediaIdentification(title);

            if (int.TryParse(year, out int releaseYear))
            {
                movieIdentification.ReleaseYear = new DateOnly(releaseYear, 1, 1);
            }
            return true;
        }
        movieIdentification = null;
        return false;
    }

    public static bool TryIdentifyMusicTrack(this IndexedFile indexedFile, Library library, IEnumerable<IndexedFile> similarIndexedFiles)
    {
        var identification = indexedFile.ParseMusicTrackPath(library);
        if (identification is null)
            return false;

        indexedFile.Identification = identification;
        return true;
    }

    /// <summary>
    /// What the path alone says about a track (title, numbers, album and artist folders, year),
    /// without touching <see cref="IndexedFile.Identification"/>. Null when no title can be read.
    /// </summary>
    public static MediaIdentification? ParseMusicTrackPath(this IndexedFile indexedFile, Library library)
    {
        string? trackTitle = indexedFile.Name;
        int? trackNumber = null;
        int? discNumber = null;

        // DDTT (0101), D-TT (1-06), Disc N, or plain "01 - Title". Parent Disc/CD folders fill disc.
        var fromName = MusicDiscTrackParser.TryParseFileName(trackTitle);
        if (fromName is not null)
        {
            trackNumber = fromName.TrackNumber;
            discNumber = fromName.DiscNumber;
            if (!string.IsNullOrWhiteSpace(fromName.TitleRemainder))
                trackTitle = fromName.TitleRemainder;
        }

        discNumber ??= MusicDiscTrackParser.TryParseDiscFromDirectory(indexedFile.ParentDirectory);

        // Clean the track title from noise
        if (StringParsingHelper.TryApplyRegexes(trackTitle, Regexes.TitleCleaningRegexes, true, out var cleanedResult))
        {
            trackTitle = cleanedResult?.Output ?? trackTitle;
        }

        if (string.IsNullOrWhiteSpace(trackTitle))
        {
            return null;
        }

        // Album name = parent directory, Artist name = grandparent directory
        // Structure: Artist/Album/01 - Track.flac  OR  Album/01 - Track.flac
        // Multi-disc: Artist/Album/Disc 2/01 - Track.flac (disc from folder, album one level up)
        var albumName = GetAlbumDirectory(indexedFile, library);
        if (discNumber is not null
            && MusicDiscTrackParser.TryParseDiscFromDirectory(indexedFile.ParentDirectory) is not null)
        {
            albumName = GetGrandparentDirectory(indexedFile, library) is string discParent
                ? discParent
                : albumName;
            // When ParentDirectory is "Disc 2", album is the folder above and artist is above that.
        }

        var artistName = albumName is not null
            ? (MusicDiscTrackParser.TryParseDiscFromDirectory(indexedFile.ParentDirectory) is not null
                ? GetGreatGrandparentDirectory(indexedFile, library)
                : GetGrandparentDirectory(indexedFile, library))
            : null;

        // Extract year from album directory name if present
        DateOnly? releaseYear = null;

        // No artist folder above: "Artist - Album" and "Artist - 1998 - Album" carry both names.
        if (artistName is null
            && albumName is not null
            && MusicAlbumSearchPlanner.SplitArtistAlbumAndYear(albumName) is { } split)
        {
            artistName = split.Artist;
            albumName = split.Album;
            if (split.Year is int folderYear)
                releaseYear = new DateOnly(folderYear, 1, 1);
        }

        if (releaseYear is null && !string.IsNullOrEmpty(albumName) &&
            StringParsingHelper.TryApplyRegexes(albumName, Regexes.YearExtractionRegexes, false, out var albumYearResult))
        {
            if (int.TryParse(albumYearResult?.Output, out int year))
            {
                releaseYear = new DateOnly(year, 1, 1);
            }
            albumName = albumYearResult?.TrimmedInput ?? albumName;
        }

        return new MediaIdentification(trackTitle)
        {
            ReleaseYear = releaseYear,
            TrackNumber = trackNumber,
            DiscNumber = discNumber,
            AlbumName = albumName,
            ArtistName = artistName
        };
    }

    private static string? GetAlbumDirectory(IndexedFile indexedFile, Library library)
    {
        var directory = Path.GetDirectoryName(indexedFile.Path);
        if (string.IsNullOrEmpty(directory)) return null;

        var normalizedDir = Path.GetFullPath(directory);
        var normalizedRoot = Path.GetFullPath(library.RootPath!);
        if (string.Equals(normalizedDir, normalizedRoot, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return indexedFile.ParentDirectory;
    }

    private static string? GetGrandparentDirectory(IndexedFile indexedFile, Library library)
    {
        var directory = Path.GetDirectoryName(indexedFile.Path);
        if (string.IsNullOrEmpty(directory)) return null;

        var grandparent = Path.GetDirectoryName(directory);
        if (string.IsNullOrEmpty(grandparent)) return null;

        // Don't return the library root as the grandparent
        var normalizedGrandparent = Path.GetFullPath(grandparent);
        var normalizedRoot = Path.GetFullPath(library.RootPath!);
        if (string.Equals(normalizedGrandparent, normalizedRoot, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Path.GetFileName(grandparent);
    }

    private static string? GetGreatGrandparentDirectory(IndexedFile indexedFile, Library library)
    {
        var directory = Path.GetDirectoryName(indexedFile.Path);
        if (string.IsNullOrEmpty(directory)) return null;

        var grandparent = Path.GetDirectoryName(directory);
        if (string.IsNullOrEmpty(grandparent)) return null;

        var greatGrandparent = Path.GetDirectoryName(grandparent);
        if (string.IsNullOrEmpty(greatGrandparent)) return null;

        var normalized = Path.GetFullPath(greatGrandparent);
        var normalizedRoot = Path.GetFullPath(library.RootPath!);
        if (string.Equals(normalized, normalizedRoot, StringComparison.OrdinalIgnoreCase))
            return null;

        return Path.GetFileName(greatGrandparent);
    }

    public static bool TryIdentifySerieEpisode(this IndexedFile indexedFile, Library library, IEnumerable<IndexedFile> similarIndexedFiles)
    {
        var fileName = indexedFile.Name;
        var (pathProviderName, pathProviderId) = MetadataProviderPathIdParser.TryParseFromPaths(
            indexedFile.Path,
            indexedFile.Name,
            indexedFile.ParentDirectory,
            Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(indexedFile.Path) ?? string.Empty)));

        // Clean anime fansub tags from filename before parsing
        var cleanedFileName = CleanAnimeTags(fileName);
        cleanedFileName = MetadataProviderPathIdParser.StripProviderIdTokens(cleanedFileName);

        // Try SxxExx pattern first (highest priority)
        var sxxExxMatch = Regexes.EpisodeSxxExx().Match(cleanedFileName);
        if (sxxExxMatch.Success)
        {
            var seasonNumber = int.Parse(sxxExxMatch.Groups["season"].Value);
            var episodeNumber = int.Parse(sxxExxMatch.Groups["episode"].Value);
            var seriesTitle = ExtractSeriesTitle(cleanedFileName, sxxExxMatch.Index, indexedFile, library);
            seriesTitle = MetadataProviderPathIdParser.StripProviderIdTokens(seriesTitle);
            var releaseYear = ExtractReleaseYear(seriesTitle, indexedFile, library, out var cleanedSeriesTitle);
            cleanedSeriesTitle = MetadataProviderPathIdParser.StripProviderIdTokens(cleanedSeriesTitle);

            if (string.IsNullOrWhiteSpace(cleanedSeriesTitle)) return false;

            if (sxxExxMatch.Groups["multiEp"].Success)
            {
                // Multi-episode detected - only take the first episode, as per plan
            }

            indexedFile.Identification = new MediaIdentification(cleanedSeriesTitle)
            {
                ReleaseYear = releaseYear,
                SeriesTitle = cleanedSeriesTitle,
                SeasonNumber = seasonNumber,
                EpisodeNumber = episodeNumber,
                ProviderName = pathProviderName,
                ProviderExternalId = pathProviderId
            };
            return true;
        }

        // Try NxNN pattern (e.g. 1x01)
        var nxnnMatch = Regexes.EpisodeNxNN().Match(cleanedFileName);
        if (nxnnMatch.Success)
        {
            var seasonNumber = int.Parse(nxnnMatch.Groups["season"].Value);
            var episodeNumber = int.Parse(nxnnMatch.Groups["episode"].Value);
            var seriesTitle = ExtractSeriesTitle(cleanedFileName, nxnnMatch.Index, indexedFile, library);
            seriesTitle = MetadataProviderPathIdParser.StripProviderIdTokens(seriesTitle);
            var releaseYear = ExtractReleaseYear(seriesTitle, indexedFile, library, out var cleanedSeriesTitle);
            cleanedSeriesTitle = MetadataProviderPathIdParser.StripProviderIdTokens(cleanedSeriesTitle);

            if (string.IsNullOrWhiteSpace(cleanedSeriesTitle)) return false;

            indexedFile.Identification = new MediaIdentification(cleanedSeriesTitle)
            {
                ReleaseYear = releaseYear,
                SeriesTitle = cleanedSeriesTitle,
                SeasonNumber = seasonNumber,
                EpisodeNumber = episodeNumber,
                ProviderName = pathProviderName,
                ProviderExternalId = pathProviderId
            };
            return true;
        }

        // "01 - Title" inside a season folder -> S{folder}E{NN} (not anime absolute numbering)
        var seasonFromFolder = ExtractSeasonFromFolder(indexedFile, library);
        if (seasonFromFolder.HasValue
            && Regexes.TryParseLeadingEpisodeNumber(cleanedFileName, out var leadingEpisodeNumber))
        {
            var seriesTitle = ExtractSeriesTitle(cleanedFileName, 0, indexedFile, library);
            seriesTitle = MetadataProviderPathIdParser.StripProviderIdTokens(seriesTitle);
            var releaseYear = ExtractReleaseYear(seriesTitle, indexedFile, library, out var cleanedSeriesTitle);
            cleanedSeriesTitle = MetadataProviderPathIdParser.StripProviderIdTokens(cleanedSeriesTitle);

            if (string.IsNullOrWhiteSpace(cleanedSeriesTitle)) return false;

            indexedFile.Identification = new MediaIdentification(cleanedSeriesTitle)
            {
                ReleaseYear = releaseYear,
                SeriesTitle = cleanedSeriesTitle,
                SeasonNumber = seasonFromFolder,
                EpisodeNumber = leadingEpisodeNumber,
                ProviderName = pathProviderName,
                ProviderExternalId = pathProviderId
            };
            return true;
        }

        // Try absolute numbering (anime: "Show Name - 1001")
        var absoluteMatch = Regexes.EpisodeAbsolute().Match(cleanedFileName);
        if (absoluteMatch.Success)
        {
            var episodeStr = absoluteMatch.Groups["episode"].Value;
            var episodeNum = int.Parse(episodeStr);

            // Guard against false positives: resolution patterns
            if (Regexes.ResolutionPattern().IsMatch(cleanedFileName)) return false;

            // Guard: numbers in the range 1928-2500 are likely years, not episodes
            if (episodeNum is >= 1928 and <= 2500) return false;

            var seriesTitle = ExtractSeriesTitle(cleanedFileName, absoluteMatch.Index, indexedFile, library);
            seriesTitle = MetadataProviderPathIdParser.StripProviderIdTokens(seriesTitle);
            var releaseYear = ExtractReleaseYear(seriesTitle, indexedFile, library, out var cleanedSeriesTitle);
            cleanedSeriesTitle = MetadataProviderPathIdParser.StripProviderIdTokens(cleanedSeriesTitle);

            if (string.IsNullOrWhiteSpace(cleanedSeriesTitle)) return false;

            indexedFile.Identification = new MediaIdentification(cleanedSeriesTitle)
            {
                ReleaseYear = releaseYear,
                SeriesTitle = cleanedSeriesTitle,
                SeasonNumber = seasonFromFolder,
                AbsoluteNumber = episodeNum,
                ProviderName = pathProviderName,
                ProviderExternalId = pathProviderId
            };
            return true;
        }

        return false;
    }

    private static string CleanAnimeTags(string fileName)
    {
        // Remove [SubGroup], [1080p], [CRC32], v2 etc.
        var cleaned = Regexes.AnimeTags().Replace(fileName, " ");
        // Convert dots/underscores to spaces (except file extension dots handled earlier)
        cleaned = cleaned.Replace('_', ' ');
        // Only replace dots that are between word characters (not leading/trailing)
        cleaned = Regex.Replace(cleaned, @"(?<=\w)\.(?=\w)", " ");
        // Collapse multiple spaces
        cleaned = Regex.Replace(cleaned, @"\s{2,}", " ").Trim();
        return cleaned;
    }

    private static string ExtractSeriesTitle(string cleanedFileName, int patternIndex, IndexedFile indexedFile, Library library)
    {
        // Try to extract title from filename before the episode pattern
        if (patternIndex > 0)
        {
            var titlePart = cleanedFileName[..patternIndex].Trim().TrimEnd('-', '.', '_', ' ');
            if (!string.IsNullOrWhiteSpace(titlePart))
                return titlePart;
        }

        // Fallback: use directory structure
        // If there's a season folder, use grandparent; otherwise use parent
        var directory = Path.GetDirectoryName(indexedFile.Path);
        if (string.IsNullOrEmpty(directory)) return string.Empty;

        var dirName = Path.GetFileName(directory);
        if (!string.IsNullOrEmpty(dirName) && Regexes.IsSeasonFolder(dirName))
        {
            // Current parent is a season folder, use grandparent as series title
            var grandparent = Path.GetDirectoryName(directory);
            if (!string.IsNullOrEmpty(grandparent))
            {
                var gpName = Path.GetFileName(grandparent);
                var normalizedGp = Path.GetFullPath(grandparent);
                var normalizedRoot = Path.GetFullPath(library.RootPath!);
                if (!string.Equals(normalizedGp, normalizedRoot, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrEmpty(gpName))
                {
                    return gpName;
                }
            }

            var strippedFromSeasonFolder = Regexes.StripSeasonFolderDecorations(dirName);
            if (!string.IsNullOrWhiteSpace(strippedFromSeasonFolder))
                return strippedFromSeasonFolder;
        }

        // Use parent directory if it's not the library root
        if (!string.IsNullOrEmpty(dirName))
        {
            var normalizedDir = Path.GetFullPath(directory);
            var normalizedRoot = Path.GetFullPath(library.RootPath!);
            if (!string.Equals(normalizedDir, normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                return dirName;
            }
        }

        return string.Empty;
    }

    private static int? ExtractSeasonFromFolder(IndexedFile indexedFile, Library library)
    {
        var directory = Path.GetDirectoryName(indexedFile.Path);
        if (string.IsNullOrEmpty(directory)) return null;

        var dirName = Path.GetFileName(directory);
        if (string.IsNullOrEmpty(dirName)) return null;

        return Regexes.TryParseSeasonFolder(dirName, out var season) ? season : null;
    }

    private static DateOnly? ExtractReleaseYear(string title, IndexedFile indexedFile, Library library, out string cleanedTitle)
    {
        cleanedTitle = title;
        DateOnly? releaseYear = null;

        // Try extracting year from the series title
        if (StringParsingHelper.TryApplyRegexes(title, Regexes.YearExtractionRegexes, false, out var yearResult))
        {
            if (int.TryParse(yearResult?.Output, out int year))
            {
                releaseYear = new DateOnly(year, 1, 1);
            }
            cleanedTitle = yearResult?.TrimmedInput ?? title;
        }

        // If no year from title, try from parent/grandparent directories
        if (!releaseYear.HasValue)
        {
            var directory = Path.GetDirectoryName(indexedFile.Path);
            if (!string.IsNullOrEmpty(directory))
            {
                var dirName = Path.GetFileName(directory);
                if (!string.IsNullOrEmpty(dirName))
                {
                    if (Regexes.IsSeasonFolder(dirName))
                    {
                        releaseYear = TryExtractYearFromDirectory(Path.GetDirectoryName(directory));
                    }
                    else
                    {
                        releaseYear = TryExtractYearFromDirectoryName(dirName);
                    }
                }

                if (!releaseYear.HasValue)
                    releaseYear = TryExtractYearFromDirectory(Path.GetDirectoryName(directory));
            }
        }

        // Clean the title
        if (StringParsingHelper.TryApplyRegexes(cleanedTitle, Regexes.TitleCleaningRegexes, true, out var cleanedResult))
        {
            cleanedTitle = cleanedResult?.Output ?? cleanedTitle;
        }

        return releaseYear;
    }

    private static DateOnly? TryExtractYearFromDirectory(string? directoryPath)
    {
        if (string.IsNullOrEmpty(directoryPath))
            return null;

        var directoryName = Path.GetFileName(directoryPath);
        return TryExtractYearFromDirectoryName(directoryName);
    }

    private static DateOnly? TryExtractYearFromDirectoryName(string? directoryName)
    {
        if (string.IsNullOrEmpty(directoryName))
            return null;

        if (StringParsingHelper.TryApplyRegexes(directoryName, Regexes.YearExtractionRegexes, false, out var yearResult)
            && int.TryParse(yearResult?.Output, out var year))
        {
            return new DateOnly(year, 1, 1);
        }

        return null;
    }
}

// Movie:
// One file can represent one movie or a part of a movie
// Can have a parent directory or none
// Title must be in filename or parent directory
// Release year should be in filename or parent directory

// MusicTrack:
// One file must represent one track
// Can have one or two parent directories or none
// Artist name must be in filename or parent directory or parent parent directory
// Album name must be in filename or parent directory
// Track title can be in filename
// Album release year must be in filename or parent directory

// SerieEpisode:
// One file can represent one episode or a part of an episode or multiple episodes
// Can have one or two parent directories or none
// Serie title must be in filename or parent directory or parent parent directory
// Episode(s) number(s) must be in filename (SxxExx, NxNN, leading NN in a season folder, or absolute)
// Season number must exist and can be in filename or parent directory
// (including "Show - Saison 01 - DVDRip ..." release folders)
// Episode(s) title(s) can be in filename
// Release year should be in filename or parent directory or parent parent directory
