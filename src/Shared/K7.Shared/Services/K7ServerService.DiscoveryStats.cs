using K7.Shared.Json;
using System.Net.Http.Json;
using K7.Shared.Dtos.Discovery;

namespace K7.Shared.Services;

public partial class K7ServerService
{
    public Task<DiscoveryStatsDto?> GetDiscoveryStatsAsync(
        string period = "month", DateTime? from = null, DateTime? to = null, CancellationToken cancellationToken = default) =>
        GetDiscoveryStatsAsync("api/stats/discovery", period, userId: null, from, to, cancellationToken);

    public Task<DiscoveryStatsDto?> GetAdminDiscoveryStatsAsync(
        string period = "month", Guid? userId = null, DateTime? from = null, DateTime? to = null, CancellationToken cancellationToken = default) =>
        GetDiscoveryStatsAsync("api/admin/stats/discovery", period, userId, from, to, cancellationToken);

    // Null when the account may not read the figures: the pages then show no block.
    private async Task<DiscoveryStatsDto?> GetDiscoveryStatsAsync(
        string path, string period, Guid? userId, DateTime? from, DateTime? to, CancellationToken cancellationToken)
    {
        var queryParams = new List<string> { $"period={Uri.EscapeDataString(period)}" };
        if (userId.HasValue) queryParams.Add($"userId={userId.Value}");
        if (from.HasValue) queryParams.Add($"from={from.Value:O}");
        if (to.HasValue) queryParams.Add($"to={to.Value:O}");

        var response = await HttpClient.GetAsync($"{path}?{string.Join("&", queryParams)}", cancellationToken);
        if (!response.IsSuccessStatusCode)
            return null;

        return await response.Content.ReadFromK7JsonAsync<DiscoveryStatsDto>(_serializerOptions, cancellationToken);
    }
}
