namespace K7.Shared.Dtos.Requests;

/// <summary>Filters and sort of the list of the reports sent by the devices.</summary>
public sealed record ClientDiagnosticReportsPageRequest
{
    public Guid? UserId { get; init; }
    public Guid? DeviceId { get; init; }
    public string? Platform { get; init; }

    /// <summary>Text looked up in the user, the device, the version and the platform.</summary>
    public string? Search { get; init; }

    public ClientDiagnosticReportsOrderingOption Sort { get; init; }
}

public enum ClientDiagnosticReportsOrderingOption
{
    CreatedDesc,
    CreatedAsc,
    SizeDesc
}
