using System.Linq.Expressions;
using K7.Server.Domain.Entities.Medias;

namespace K7.Server.Application.Common.QueryExtensions;

/// <summary>
/// Orders albums by the last time one of their files reached the library: a file indexed, a file
/// changed on disk, a track created for a file, or the album itself created. Metadata edits and
/// refreshes do not move an album, so the OpenSubsonic "newest" list follows the files.
/// </summary>
public static class MusicAlbumFileActivityExtensions
{
    public static readonly Expression<Func<MusicAlbum, DateTimeOffset>> LatestFileActivity = a =>
        a.Tracks
            .SelectMany(t => t.IndexedFiles, (t, f) => new { TrackCreated = t.Created, FileCreated = f.Created, FileWritten = f.LastWriteTimeUtc })
            .Max(x => (DateTimeOffset?)(x.FileWritten > x.FileCreated
                ? (x.FileWritten > x.TrackCreated ? x.FileWritten : x.TrackCreated)
                : (x.FileCreated > x.TrackCreated ? x.FileCreated : x.TrackCreated)))
        > (DateTimeOffset?)a.Created
            ? a.Tracks
                .SelectMany(t => t.IndexedFiles, (t, f) => new { TrackCreated = t.Created, FileCreated = f.Created, FileWritten = f.LastWriteTimeUtc })
                .Max(x => (DateTimeOffset?)(x.FileWritten > x.FileCreated
                    ? (x.FileWritten > x.TrackCreated ? x.FileWritten : x.TrackCreated)
                    : (x.FileCreated > x.TrackCreated ? x.FileCreated : x.TrackCreated)))!.Value
            : a.Created;

    public static IOrderedQueryable<MusicAlbum> OrderByLatestFileActivity(this IQueryable<MusicAlbum> albums) =>
        albums.OrderByDescending(LatestFileActivity).ThenBy(a => a.Id);

    /// <summary>Albums whose <see cref="LatestFileActivity"/> is after <paramref name="since"/>.</summary>
    public static IQueryable<MusicAlbum> WhereFileActivityAfter(this IQueryable<MusicAlbum> albums, DateTimeOffset since) =>
        albums.Where(a => a.Created > since
            || a.Tracks.Any(t => t.Created > since && t.IndexedFiles.Any())
            || a.Tracks.Any(t => t.IndexedFiles.Any(f => f.Created > since || f.LastWriteTimeUtc > since)));
}
