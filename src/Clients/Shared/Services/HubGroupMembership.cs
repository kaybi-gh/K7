namespace K7.Clients.Shared.Services;

/// <summary>
/// Who, on this client, listens to a group of the hub. Several parts of the screen may listen
/// to the same group (the navigation and an admin panel): the connection stays in the group
/// until the last of them leaves, so a panel that closes does not silence the others.
/// </summary>
public sealed class HubGroupMembership
{
    private readonly Dictionary<string, HashSet<object>> _owners = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();

    /// <summary>The connection is, or has to be, in the group.</summary>
    public bool Contains(string group)
    {
        lock (_lock)
            return _owners.ContainsKey(group);
    }

    /// <summary>Notes that the owner listens to the group. Joining twice counts once.</summary>
    public void Join(string group, object owner)
    {
        lock (_lock)
        {
            if (!_owners.TryGetValue(group, out var owners))
                _owners[group] = owners = new HashSet<object>(ReferenceEqualityComparer.Instance);
            owners.Add(owner);
        }
    }

    /// <summary>
    /// Notes that the owner no longer listens. True when nobody listens any more: the
    /// connection may then leave the group.
    /// </summary>
    public bool Leave(string group, object owner)
    {
        lock (_lock)
        {
            if (!_owners.TryGetValue(group, out var owners))
                return true;

            owners.Remove(owner);
            if (owners.Count > 0)
                return false;

            _owners.Remove(group);
            return true;
        }
    }
}
