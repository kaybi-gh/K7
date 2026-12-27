namespace K7.Shared.Dtos.Requests;

/// <summary>The items of a playlist, in the order to give them.</summary>
public sealed record SetPlaylistOrderRequest
{
    public required IReadOnlyList<Guid> ItemIds { get; init; }
}
