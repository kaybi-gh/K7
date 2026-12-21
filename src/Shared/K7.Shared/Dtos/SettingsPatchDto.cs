using System.Text.Json.Nodes;

namespace K7.Shared.Dtos;

/// <summary>
/// Change to a group of settings an account inherits from the server. Settings that are not
/// named keep their state: chosen by the account, or following the server.
/// </summary>
public sealed record SettingsPatchDto
{
    /// <summary>
    /// The settings the account just chose, by JSON name. Each one belongs to the account from
    /// then on, even when its value is the one of the server. A null is a choice too.
    /// </summary>
    public JsonObject Values { get; init; } = [];

    /// <summary>JSON names of the settings that go back to following the server.</summary>
    public IReadOnlyList<string> FollowServer { get; init; } = [];

    public bool IsEmpty => Values.Count == 0 && FollowServer.Count == 0;
}
