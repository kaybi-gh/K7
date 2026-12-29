using K7.Server.Domain.Enums;

namespace K7.Shared.Dtos.Diagnostics;

public sealed record IgnoreDiagnosticItemsRequest
{
    public required DiagnosticIssue Issue { get; init; }

    /// <summary>Null for every line of the issue the filters below leave.</summary>
    public IReadOnlyList<Guid>? EntityIds { get; init; }
    public Guid? LibraryId { get; init; }
    public string? Search { get; init; }

    /// <summary>False puts the lines back in the lists.</summary>
    public required bool Ignored { get; init; }
}
