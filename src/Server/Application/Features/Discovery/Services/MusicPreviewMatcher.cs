using System.Globalization;
using System.Text;
using K7.Server.Application.Common.Interfaces;

namespace K7.Server.Application.Features.Discovery.Services;

/// <summary>
/// Tells which track of the music provider a track of the preview service is. The two services
/// share no identifier and do not always list the same edition: a track is matched by its
/// title, and a track that cannot be matched for sure is left without a preview rather than
/// given the one of another track.
/// </summary>
public static class MusicPreviewMatcher
{
    /// <summary>Letters and digits in lower case, without accents: what two spellings of one name share.</summary>
    public static string Normalize(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var builder = new StringBuilder(value.Length);
        foreach (var c in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsLetterOrDigit(c))
                builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }

    /// <summary>
    /// The address of the preview of each track that has one, by the position of the track.
    /// A track goes first to the preview of the same title. One still without a preview takes
    /// the one at its own place when a title holds the other ("Song" and "Song - Remastered").
    /// </summary>
    public static IReadOnlyDictionary<int, string> Match(
        IReadOnlyList<ExternalTrack> tracks, IReadOnlyList<MusicPreviewTrack> previews)
    {
        var ordered = previews.OrderBy(p => p.Disc).ThenBy(p => p.Position).ToList();
        var names = ordered.Select(p => Normalize(p.Title)).ToList();
        var taken = new bool[ordered.Count];
        var matched = new Dictionary<int, string>();

        foreach (var track in tracks)
        {
            var name = Normalize(track.Title);
            if (name.Length == 0)
                continue;

            for (var i = 0; i < ordered.Count; i++)
            {
                if (taken[i] || names[i] != name)
                    continue;

                taken[i] = true;
                matched[track.Position] = ordered[i].Url;
                break;
            }
        }

        for (var index = 0; index < tracks.Count && index < ordered.Count; index++)
        {
            var track = tracks[index];
            if (taken[index] || matched.ContainsKey(track.Position))
                continue;

            var name = Normalize(track.Title);
            if (name.Length == 0 || names[index].Length == 0)
                continue;

            if (name.Contains(names[index], StringComparison.Ordinal) || names[index].Contains(name, StringComparison.Ordinal))
            {
                taken[index] = true;
                matched[track.Position] = ordered[index].Url;
            }
        }

        return matched;
    }
}
