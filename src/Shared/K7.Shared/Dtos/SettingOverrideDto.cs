using System.Text.Json.Nodes;

namespace K7.Shared.Dtos;

/// <summary>
/// A setting an account chose for itself, next to the value it would follow otherwise. Settings
/// that follow the server are not listed.
/// </summary>
public sealed record SettingOverrideDto
{
    /// <summary>One of <see cref="Constants.InheritedSettingsSectionNames"/>.</summary>
    public required string Section { get; init; }

    /// <summary>JSON name of the setting in its section.</summary>
    public required string Name { get; init; }

    /// <summary>The library the choice is limited to. Null for the others.</summary>
    public Guid? LibraryId { get; init; }

    public string? LibraryTitle { get; init; }

    public JsonNode? Value { get; init; }

    /// <summary>
    /// What applies without the choice: the value of the server, or for a library the choice the
    /// account made for all of them.
    /// </summary>
    public JsonNode? Inherited { get; init; }

    /// <summary>For a whole page (<see cref="IsWhole"/>), each of its settings that differs from the server.</summary>
    public IReadOnlyList<SettingOverrideDetailDto> Details { get; init; } = [];

    /// <summary>The choice says the same as what it replaces. It is still a choice.</summary>
    public bool SameAsInherited => IsWhole ? Details.Count == 0 : JsonNode.DeepEquals(Value, Inherited);

    /// <summary>
    /// The choice covers a whole page of the interface (<see cref="Constants.InterfaceSettingNames"/>):
    /// it is given back at once, and <see cref="Details"/> says what differs.
    /// </summary>
    public bool IsWhole => Section == Constants.InheritedSettingsSectionNames.Interface && Value is null && Inherited is null;
}
