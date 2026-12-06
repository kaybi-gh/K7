using System.Text.Json;
using K7.Server.Application.Common.Extensions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Settings;
using K7.Shared.Dtos.Federation.Social;
using K7.Shared.Json;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Application.Features.Recommendations.Services;

/// <summary>
/// Tells whose playback may feed what other users are shown: the "users who watched this also
/// watched" recommendations and the "Popular on this server" row. A user can opt out in their
/// social settings; their own recommendations keep working.
/// </summary>
public sealed class ServerActivityPrivacy(IApplicationDbContext context, IBoundedMemoryCache cache)
{
    /// <summary>
    /// Fewest users that must have played a title before it is shown to someone else because of
    /// server activity. With one, a row could reveal what a single other person watched.
    /// </summary>
    public const int MinSupportingUsers = 2;

    private const string CacheKey = "server-activity|opted-out";

    private static readonly TimeSpan _cacheDuration = TimeSpan.FromMinutes(10);
    private static readonly JsonSerializerOptions _jsonOptions = K7JsonSerializerOptions.CreateDefault();

    public async Task<IReadOnlySet<Guid>> GetOptedOutUserIdsAsync(CancellationToken cancellationToken = default)
    {
        if (cache.TryGetValue(CacheKey, out var cached) && cached is IReadOnlySet<Guid> cachedIds)
            return cachedIds;

        var settings = await context.UserSettings
            .AsNoTracking()
            .Where(s => s.Key == UserSettingKeys.FederationPrivacy.Name)
            .Select(s => new { s.UserId, s.Value })
            .ToListAsync(cancellationToken);

        var optedOut = new HashSet<Guid>();
        foreach (var setting in settings)
        {
            if (!ContributesToServerActivity(setting.Value))
                optedOut.Add(setting.UserId);
        }

        cache.SetWithSize(CacheKey, (IReadOnlySet<Guid>)optedOut, _cacheDuration);
        return optedOut;
    }

    private static bool ContributesToServerActivity(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return true;

        try
        {
            return JsonSerializer.Deserialize<FederationPrivacySettingsDto>(json, _jsonOptions)?.ContributeToServerActivity ?? true;
        }
        catch (JsonException)
        {
            // An unreadable setting is not a choice: keep the default.
            return true;
        }
    }
}
