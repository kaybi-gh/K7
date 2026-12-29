using K7.Clients.Shared.Helpers;
using K7.Clients.Shared.UI.Pages.Admin.Panels;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos.Diagnostics;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>What tells the entries of a group of duplicates apart.</summary>
internal static class DuplicateEntryText
{
    public static string Name(DuplicateEntryDto entry) =>
        entry.Year is { } year && !entry.Name.Contains($"({year})", StringComparison.Ordinal)
            ? $"{entry.Name} ({year})"
            : entry.Name;

    public static IEnumerable<string> Facts(
        IStringLocalizer<AdminDiagnosticsPanel> localizer,
        IStringLocalizer<SharedResource> shared,
        DuplicateGroupDto group,
        DuplicateEntryDto entry)
    {
        if (!group.CanMerge)
            yield return MediaTypeLabelHelper.Format(entry.MediaType?.ToString(), shared);

        if (entry.ContentCount is { } count)
        {
            yield return string.Format(
                localizer[entry.MediaType switch
                {
                    MediaType.Serie => "Episodes",
                    MediaType.MusicAlbum => "Tracks",
                    MediaType.MusicArtist => "Albums",
                    _ => "Roles"
                }],
                count);
        }
        else if (entry.FileName is { } file)
        {
            yield return entry.FileCount > 1 ? string.Format(localizer["FilesMore"], file, entry.FileCount - 1) : file;
            var size = PlaybackReleaseLabelHelper.FormatSize(entry.FilesSizeBytes);
            yield return entry.VideoResolution is { } resolution
                ? $"{PlaybackReleaseLabelHelper.FormatResolution(resolution)}, {size}"
                : size;
        }
        else
        {
            yield return localizer["NoFile"];
        }

        if (entry.MediaType is null)
            yield break;

        var plays = entry.PlayedByCount > 0 ? string.Format(localizer["PlayedBy"], entry.PlayedByCount) : localizer["NeverPlayed"].Value;
        yield return entry.ReviewCount > 0 ? $"{plays}, {string.Format(localizer["Reviews"], entry.ReviewCount)}" : plays;
    }

    /// <summary>A film that is also an episode, as anime movies often are: nothing is wrong with either.</summary>
    public static bool IsFilmAndEpisode(DuplicateGroupDto group) =>
        !group.CanMerge
        && group.Entries.Any(e => e.MediaType == MediaType.Movie)
        && group.Entries.Any(e => e.MediaType == MediaType.SerieEpisode);

    public static bool CanReIdentify(DuplicateEntryDto entry) =>
        entry.LibraryId is not null && entry.MediaType is MediaType.Movie or MediaType.Serie or MediaType.MusicAlbum;
}
