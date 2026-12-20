using System.Text.Json;
using K7.Shared.Dtos;
using K7.Shared.Json;

namespace K7.Clients.Shared.Helpers;

/// <summary>
/// Reads a <see cref="ServerInfoDto"/> kept as text: the answer of <c>/api/server-info</c>
/// (enums as strings) or the copy a client stored on the device (enums as numbers).
/// </summary>
public static class ServerInfoJson
{
    /// <summary>The server info, or null when the text is something else.</summary>
    public static ServerInfoDto? TryParse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return JsonSerializer.Deserialize(json, K7JsonContext.Default.ServerInfoDto);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
