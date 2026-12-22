using System.Globalization;
using System.Text;
using Microsoft.Extensions.Localization;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>A page or a setting that answers a search. <paramref name="Path"/> says where it is.</summary>
public sealed record SettingsSearchResult(string Label, string Path, string Href, bool IsServer);

/// <summary>What the person who searches can open.</summary>
public sealed record SettingsSearchAudience(bool IsGuest = false, bool IsAdmin = false, bool IsNative = false, bool ServerFirst = false);

/// <summary>
/// Finds pages and settings by name, by the words of <see cref="SettingsKeywords"/> or by the page
/// they are on, whatever the case and the accents. Every word of the query has to match.
/// </summary>
public sealed class SettingsSearch
{
    public const int MaxResults = 20;

    private const int LabelStartRank = 0;
    private const int LabelRank = 1;
    private const int KeywordRank = 2;
    private const int PathRank = 3;

    private readonly IReadOnlyList<Candidate> _candidates;
    private readonly bool _serverFirst;

    public SettingsSearch(IStringLocalizerFactory localizers, SettingsSearchAudience audience)
    {
        _serverFirst = audience.ServerFirst;
        var keywords = localizers.Create(typeof(SettingsKeywords));
        var pages = SettingsCatalog.Pages
            .Where(page => CanOpen(page, audience))
            .Select(page => new Candidate(
                Text(page.Title),
                page.Parent is null ? "" : Text(page.Parent),
                page.Href,
                page.IsServer,
                Keywords(page.Title)));
        var settings = SettingsCatalog.Settings
            .Where(setting => CanOpen(setting.Page, audience))
            .Select(setting => new Candidate(
                Text(setting.Label),
                setting.Page.Parent is null ? Text(setting.Page.Title) : $"{Text(setting.Page.Parent)} > {Text(setting.Page.Title)}",
                setting.Href,
                setting.Page.IsServer,
                $"{Keywords(setting.Label)} {Keywords(setting.Page.Title)}"));
        _candidates = [.. pages, .. settings];

        string Text(SettingsCatalogText text) => localizers.Create(text.Source)[text.Key];

        string Keywords(SettingsCatalogText text)
        {
            var words = keywords[text.Id];
            return words.ResourceNotFound ? "" : words.Value;
        }
    }

    public IReadOnlyList<SettingsSearchResult> Find(string? query)
    {
        var words = Normalize(query ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
            return [];

        return _candidates
            .Select(candidate => (Candidate: candidate, Rank: candidate.Rank(words)))
            .Where(match => match.Rank is not null)
            .OrderBy(match => match.Rank)
            .ThenBy(match => match.Candidate.IsServer != _serverFirst)
            .Take(MaxResults)
            .Select(match => new SettingsSearchResult(
                match.Candidate.Label,
                match.Candidate.Path,
                match.Candidate.Href,
                match.Candidate.IsServer))
            .ToList();
    }

    /// <summary>Lower case, no accents, and a space for everything that is not a letter or a digit.</summary>
    internal static string Normalize(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var character in text.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
                continue;

            builder.Append(char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : ' ');
        }

        return builder.ToString();
    }

    private static bool CanOpen(SettingsCatalogPage page, SettingsSearchAudience audience) =>
        page.IsServer
            ? audience.IsAdmin
            : (!audience.IsGuest || page.Guest) && (audience.IsNative || !page.NativeOnly);

    private sealed record Candidate(string Label, string Path, string Href, bool IsServer, string Keywords)
    {
        // Each text starts with a space, so that a word is only looked for at the start of words.
        private readonly string _label = $" {Normalize(Label)}";
        private readonly string _keywords = $" {Normalize(Keywords)}";
        private readonly string _path = $" {Normalize(Path)}";

        /// <summary>Rank of the word that matches the least well, or null when one matches nothing.</summary>
        public int? Rank(string[] words)
        {
            var worst = _label.StartsWith($" {words[0]}", StringComparison.Ordinal) ? LabelStartRank : LabelRank;
            foreach (var word in words)
            {
                var start = $" {word}";
                if (_label.Contains(start, StringComparison.Ordinal))
                    continue;
                if (_keywords.Contains(start, StringComparison.Ordinal))
                    worst = Math.Max(worst, KeywordRank);
                else if (_path.Contains(start, StringComparison.Ordinal))
                    worst = Math.Max(worst, PathRank);
                else
                    return null;
            }

            return worst;
        }
    }
}
