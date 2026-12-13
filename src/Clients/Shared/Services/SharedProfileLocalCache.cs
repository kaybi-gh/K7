using K7.Clients.Shared.Serialization;
using System.Text.Json;
using K7.Clients.Shared.Interfaces;
using K7.Shared;
using K7.Shared.Dtos.SharedProfiles;
using K7.Shared.Interfaces;

namespace K7.Clients.Shared.Services;

public class SharedProfileLocalCache(
    IDeviceStorageService storage,
    ISharedProfileApi api,
    IConnectivityService connectivity) : ISharedProfileLocalCache
{
    public IReadOnlyList<SharedProfileDto> GetCached()
    {
        var json = storage.Get(PreferenceKeys.SHARED_PROFILES_CACHE);
        if (string.IsNullOrEmpty(json))
            return [];

        try
        {
            return JsonSerializer.Deserialize(json, ClientJsonContext.Default.ListSharedProfileDto) ?? [];
        }
        catch
        {
            return [];
        }
    }

    public SharedProfileDto? FindById(Guid id) =>
        GetCached().FirstOrDefault(g => g.Id == id);

    public async Task RefreshAsync(CancellationToken cancellationToken = default)
    {
        if (!connectivity.IsOnline)
            return;

        try
        {
            var groups = await api.GetSharedProfilesAsync(cancellationToken);
            UpdateCache(groups);
        }
        catch
        {
            // Keep existing cache on failure
        }
    }

    public void UpdateCache(IReadOnlyList<SharedProfileDto> groups)
    {
        var byId = GetCached().ToDictionary(g => g.Id);
        foreach (var group in groups)
            byId[group.Id] = group;

        Persist(byId.Values);
    }

    public void Remove(Guid id)
    {
        var groups = GetCached().Where(g => g.Id != id).ToList();
        Persist(groups);
    }

    private void Persist(IEnumerable<SharedProfileDto> groups)
    {
        var json = JsonSerializer.Serialize(groups.ToList(), ClientJsonContext.Default.ListSharedProfileDto);
        storage.Set(PreferenceKeys.SHARED_PROFILES_CACHE, json);
    }
}
