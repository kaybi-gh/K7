using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Requests;

/// <summary>Filters of the list of libraries.</summary>
public sealed record LibrariesPageRequest
{
    /// <summary>Only this one.</summary>
    public Guid? Id { get; init; }

    public LibraryMediaType? MediaType { get; init; }

    /// <summary>True for the libraries of other servers, false for the ones of this server.</summary>
    public bool? IsRemote { get; init; }

    /// <summary>Text looked up in the title, the folder and the name of the other server.</summary>
    public string? Search { get; init; }
}
