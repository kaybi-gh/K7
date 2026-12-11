namespace K7.Shared.Dtos.Discovery;

/// <summary>
/// The requests of the account that were refused, failed or arrived since it last opened
/// "My requests": the number on its avatar and on the entry of its menu. For an administrator,
/// also what waits for a decision.
/// </summary>
public sealed record MediaRequestNewsDto
{
    public int Count { get; init; }

    /// <summary>
    /// What waits for an administrator: the requests and the series follows to accept or refuse,
    /// and the problem reports still open. Always 0 for another account.
    /// </summary>
    public int ToHandle { get; init; }
}
