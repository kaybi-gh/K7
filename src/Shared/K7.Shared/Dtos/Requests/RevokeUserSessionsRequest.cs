namespace K7.Shared.Dtos.Requests;

public sealed record RevokeUserSessionsRequest
{
    public Guid? KeepDeviceId { get; init; }
}
