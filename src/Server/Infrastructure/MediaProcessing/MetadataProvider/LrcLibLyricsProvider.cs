using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Reflection;
using System.Text;
using System.Text.Json;
using K7.Server.Application.Services;
using K7.Server.Domain.Interfaces;
using K7.Server.Domain.Models;
using Microsoft.Extensions.Logging;

namespace K7.Server.Infrastructure.MediaProcessing.MetadataProvider;

/// <summary>
/// Lyrics from LRCLIB (https://lrclib.net), a free community database of plain and synced lyrics.
/// </summary>
public class LrcLibLyricsProvider : ILyricsProvider
{
    public const string Host = "lrclib.net";

    private const string BaseUrl = "https://lrclib.net/api";

    /// <summary>LRCLIB matches a record when its duration is within two seconds of the request.</summary>
    private const double DurationToleranceSeconds = 2;

    /// <summary>Durations outside this range are rejected by the API.</summary>
    private const int MaxDurationSeconds = 3600;

    private static readonly TimeSpan DefaultRetryAfter = TimeSpan.FromMinutes(1);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _httpClient;
    private readonly OutboundRateLimiter _rateLimiter;
    private readonly ILogger<LrcLibLyricsProvider> _logger;

    public LrcLibLyricsProvider(HttpClient httpClient, OutboundRateLimiter rateLimiter, ILogger<LrcLibLyricsProvider> logger)
    {
        _httpClient = httpClient;
        _rateLimiter = rateLimiter;
        _logger = logger;
        var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "0.0.0";
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd($"K7/{version}");
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    public async Task<ExternalLyrics?> FindAsync(LyricsSearchQuery query, CancellationToken cancellationToken = default)
    {
        var durationSeconds = GetDurationSeconds(query.Duration);

        var exact = await GetAsync<LrcLibRecord>(BuildGetUrl(query, durationSeconds), cancellationToken);
        if (exact is not null)
            return Map(exact);

        // The exact lookup also filters on the album, which often differs between editions of the
        // same recording. Search by title and artist, then keep only a record of the same length.
        var candidates = await GetAsync<List<LrcLibRecord>>(BuildSearchUrl(query), cancellationToken);
        var match = PickBestCandidate(candidates, query, durationSeconds);
        if (match is null)
        {
            _logger.LogDebug("No LRCLIB lyrics for {Artist} - {Track}", query.ArtistName, query.TrackName);
            return null;
        }

        return Map(match);
    }

    internal static LrcLibRecord? PickBestCandidate(
        IReadOnlyList<LrcLibRecord>? candidates,
        LyricsSearchQuery query,
        int? durationSeconds)
    {
        if (candidates is null || candidates.Count == 0)
            return null;

        return candidates
            .Where(c => SameName(c.TrackName, query.TrackName) && SameName(c.ArtistName, query.ArtistName))
            .Where(c => durationSeconds is null || Math.Abs(c.Duration - durationSeconds.Value) <= DurationToleranceSeconds)
            .OrderByDescending(c => !string.IsNullOrWhiteSpace(c.SyncedLyrics))
            .ThenByDescending(c => !string.IsNullOrWhiteSpace(c.PlainLyrics))
            .ThenBy(c => durationSeconds is null ? 0 : Math.Abs(c.Duration - durationSeconds.Value))
            .FirstOrDefault();
    }

    private static bool SameName(string? left, string? right) =>
        string.Equals(Fold(left), Fold(right), StringComparison.Ordinal);

    /// <summary>Lower case, without accents or punctuation, so "Beyonce" matches "Beyoncé".</summary>
    private static string Fold(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var builder = new StringBuilder(value.Length);
        foreach (var character in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
                continue;

            if (char.IsLetterOrDigit(character))
                builder.Append(char.ToLowerInvariant(character));
        }

        return builder.ToString();
    }

    private static int? GetDurationSeconds(TimeSpan? duration)
    {
        if (duration is null)
            return null;

        var seconds = (int)Math.Round(duration.Value.TotalSeconds);
        return seconds is >= 1 and <= MaxDurationSeconds ? seconds : null;
    }

    private static string BuildGetUrl(LyricsSearchQuery query, int? durationSeconds)
    {
        var url = new StringBuilder($"{BaseUrl}/get?track_name={Uri.EscapeDataString(query.TrackName)}&artist_name={Uri.EscapeDataString(query.ArtistName)}");
        if (!string.IsNullOrWhiteSpace(query.AlbumName))
            url.Append("&album_name=").Append(Uri.EscapeDataString(query.AlbumName));
        if (durationSeconds is not null)
            url.Append("&duration=").Append(durationSeconds.Value.ToString(CultureInfo.InvariantCulture));
        return url.ToString();
    }

    private static string BuildSearchUrl(LyricsSearchQuery query) =>
        $"{BaseUrl}/search?track_name={Uri.EscapeDataString(query.TrackName)}&artist_name={Uri.EscapeDataString(query.ArtistName)}";

    private static ExternalLyrics Map(LrcLibRecord record) => new()
    {
        PlainLyrics = string.IsNullOrWhiteSpace(record.PlainLyrics) ? null : record.PlainLyrics,
        SyncedLyrics = string.IsNullOrWhiteSpace(record.SyncedLyrics) ? null : record.SyncedLyrics,
        Instrumental = record.Instrumental
    };

    private async Task<T?> GetAsync<T>(string url, CancellationToken cancellationToken)
        where T : class
    {
        await _rateLimiter.WaitAsync(Host, cancellationToken);

        using var response = await _httpClient.GetAsync(url, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var retryAfter = response.Headers.RetryAfter?.Delta
                ?? (response.Headers.RetryAfter?.Date is { } date ? date - DateTimeOffset.UtcNow : DefaultRetryAfter);
            if (retryAfter <= TimeSpan.Zero)
                retryAfter = DefaultRetryAfter;

            // LRCLIB asks clients to add up to 30% of jitter on top of Retry-After.
            _rateLimiter.ReportRetryAfter(Host, retryAfter * (1 + (Random.Shared.NextDouble() * 0.3)));
            _logger.LogWarning("LRCLIB rate limit reached, pausing lookups for {RetryAfterSeconds}s", (int)retryAfter.TotalSeconds);
        }

        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
    }

    internal sealed record LrcLibRecord
    {
        public string? TrackName { get; init; }
        public string? ArtistName { get; init; }
        public string? AlbumName { get; init; }
        public double Duration { get; init; }
        public bool Instrumental { get; init; }
        public string? PlainLyrics { get; init; }
        public string? SyncedLyrics { get; init; }
    }
}
