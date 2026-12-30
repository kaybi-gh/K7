using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;

namespace K7.Clients.Shared.Services;

public sealed class FeedHubHostService : IFeedHubHostService
{
    private readonly List<FeedHubKey> _mountedKeys = [];
    private readonly object _sync = new();
    private int? _maxNonHomeKeys;
    private string? _lastUri;

    public event Action? Changed;

    public bool IsEnabled { get; private set; }

    public bool IsHubRouteActive { get; private set; }

    public FeedHubKey? ActiveKey { get; private set; }

    public IReadOnlyList<FeedHubKey> MountedKeys
    {
        get
        {
            lock (_sync)
            {
                return _mountedKeys.ToList();
            }
        }
    }

    public void SetEnabled(bool enabled)
    {
        if (IsEnabled == enabled)
            return;

        IsEnabled = enabled;
        if (!enabled)
        {
            lock (_sync)
            {
                _mountedKeys.Clear();
            }

            ActiveKey = null;
            IsHubRouteActive = false;
            NotifyChanged();
            return;
        }

        // FeedHubPageHost may call UpdateLocation during the first render while
        // MainLayout is still awaiting OnInitializedAsync (auth/hub). Replay the
        // last URI so hub routes (e.g. Home on refresh) become active.
        if (_lastUri is not null)
            ApplyLocation(_lastUri);
        else
            NotifyChanged();
    }

    public void SetMountLimit(int? maxNonHomeKeys)
    {
        if (maxNonHomeKeys is < 0)
            throw new ArgumentOutOfRangeException(nameof(maxNonHomeKeys));

        if (_maxNonHomeKeys == maxNonHomeKeys)
            return;

        _maxNonHomeKeys = maxNonHomeKeys;

        lock (_sync)
        {
            if (PruneNonHomeKeysUnlocked())
                NotifyChanged();
        }
    }

    public bool ShouldDelegateRoute(string uri) => IsEnabled && TryParseHubRoute(uri, out _);

    private bool TryParseHubRoute(string uri, out FeedHubKey key)
    {
        key = default;

        if (!Uri.TryCreate(uri, UriKind.Absolute, out var absolute))
            return false;

        var path = absolute.AbsolutePath.TrimEnd('/');
        if (string.IsNullOrEmpty(path))
            path = "/";

        if (path == "/")
        {
            key = FeedHubKey.Home;
            return true;
        }

        const string libraryPrefix = "/library-groups/";
        if (path.StartsWith(libraryPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var idSegment = path[libraryPrefix.Length..].Split('/', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (Guid.TryParse(idSegment, out var groupId))
            {
                key = FeedHubKey.ForLibraryGroup(groupId);
                return true;
            }
        }

        // Discover and its Browse view keep their rows, their pages and their scroll when a
        // title is opened and the back button brings them back, like Home.
        if (path.Equals("/discover", StringComparison.OrdinalIgnoreCase))
        {
            key = FeedHubKey.Discover;
            return true;
        }

        if (path.Equals("/discover/browse", StringComparison.OrdinalIgnoreCase))
        {
            key = FeedHubKey.DiscoverBrowse;
            return true;
        }

        // So does the page of an artist, from which its albums are opened one by one.
        const string artistPrefix = "/discover/artists/";
        if (path.StartsWith(artistPrefix, StringComparison.OrdinalIgnoreCase))
        {
            var idSegment = path[artistPrefix.Length..];
            if (!idSegment.Contains('/', StringComparison.Ordinal) && Guid.TryParse(idSegment, out var artistId))
            {
                key = FeedHubKey.ForDiscoverArtist(artistId);
                return true;
            }

            return false;
        }

        if (!path.Equals("/explore", StringComparison.OrdinalIgnoreCase))
            return false;

        var query = absolute.Query;
        if (TryGetQueryValue(query, "library-group", out var groupValue)
            && Guid.TryParse(groupValue, out var exploreGroupId))
        {
            key = FeedHubKey.ForExploreGroup(exploreGroupId);
            return true;
        }

        // Its cards come back with their pictures already drawn.
        key = FeedHubKey.Explore;
        return true;
    }

    public void UpdateLocation(string uri)
    {
        _lastUri = uri;

        if (!IsEnabled)
            return;

        ApplyLocation(uri);
    }

    private void ApplyLocation(string uri)
    {
        var previousActive = ActiveKey;
        var previousHubActive = IsHubRouteActive;
        var mountChanged = false;

        if (TryParseHubRoute(uri, out var key))
        {
            lock (_sync)
            {
                // Same hub page with only query changes (e.g. library-group filters)
                // must not reshuffle mounts or notify - that re-runs keep-alive page init.
                var existing = _mountedKeys.IndexOf(key);
                if (existing < 0 || existing != _mountedKeys.Count - 1)
                {
                    TouchMountedKeyUnlocked(key);
                    mountChanged = true;
                }

                mountChanged |= PruneNonHomeKeysUnlocked();
            }

            ActiveKey = key;
            IsHubRouteActive = true;
        }
        else
        {
            // Keep ActiveKey so the last hub page stays laid out while parked
            // (visibility hide). Clearing it would display:none-equivalent all pages
            // and reset Embla / scroll state.
            IsHubRouteActive = false;
        }

        if (ActiveKey != previousActive || IsHubRouteActive != previousHubActive || mountChanged)
            NotifyChanged();
    }

    private void TouchMountedKeyUnlocked(FeedHubKey key)
    {
        var existing = _mountedKeys.IndexOf(key);
        if (existing >= 0)
            _mountedKeys.RemoveAt(existing);

        _mountedKeys.Add(key);
    }

    private bool PruneNonHomeKeysUnlocked()
    {
        if (_maxNonHomeKeys is not { } limit)
            return false;

        var removed = false;
        while (CountNonHomeUnlocked() > limit)
        {
            var evictIndex = _mountedKeys.FindIndex(k => !IsAlwaysKept(k));
            if (evictIndex < 0)
                break;

            _mountedKeys.RemoveAt(evictIndex);
            removed = true;
        }

        return removed;
    }

    private int CountNonHomeUnlocked() =>
        _mountedKeys.Count(k => !IsAlwaysKept(k));

    // Home, and Explore, which is a few cards and the way into every library.
    private static bool IsAlwaysKept(FeedHubKey key) => key.Kind is FeedHubKind.Home or FeedHubKind.Explore;

    private static bool TryGetQueryValue(string query, string key, out string? value)
    {
        value = null;
        if (string.IsNullOrEmpty(query))
            return false;

        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = pair.Split('=', 2);
            if (parts.Length == 0 || !string.Equals(Uri.UnescapeDataString(parts[0]), key, StringComparison.OrdinalIgnoreCase))
                continue;

            value = parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : "";
            return true;
        }

        return false;
    }

    private void NotifyChanged() => Changed?.Invoke();
}
