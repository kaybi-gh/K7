namespace K7.Shared.Dtos.Discovery;

/// <summary>
/// The requests of the account that were refused, failed or arrived since it last opened
/// "My requests": the number on its avatar and on the entry of its menu.
/// </summary>
public sealed record MediaRequestNewsDto
{
    public int Count { get; init; }
}
