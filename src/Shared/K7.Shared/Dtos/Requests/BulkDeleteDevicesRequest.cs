namespace K7.Shared.Dtos.Requests;

public sealed record BulkDeleteDevicesRequest
{
    public required IReadOnlyList<Guid> Ids { get; init; }
}
