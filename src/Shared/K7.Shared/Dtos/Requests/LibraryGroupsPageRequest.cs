using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Requests;

/// <summary>Filters of the list of library groups.</summary>
public sealed record LibraryGroupsPageRequest
{
    /// <summary>Only this one.</summary>
    public Guid? Id { get; init; }

    public LibraryMediaType? MediaType { get; init; }

    /// <summary>Text looked up in the title of the group and of its libraries.</summary>
    public string? Search { get; init; }
}
