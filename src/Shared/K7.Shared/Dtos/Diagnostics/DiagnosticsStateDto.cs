namespace K7.Shared.Dtos.Diagnostics;

/// <summary>
/// How many elements are fine, and how many are not. Each one counts once, under its most serious
/// issue: the titles, with the issues of their files, the files without a title and the folders
/// that cannot be read.
/// </summary>
public sealed record DiagnosticsStateDto
{
    public required int HealthyCount { get; init; }
    public required int ToCompleteCount { get; init; }
    public required int ToCheckCount { get; init; }
    public required int BlockedCount { get; init; }

    /// <summary>The lines an administrator chose to ignore. Not in the counts above.</summary>
    public int IgnoredCount { get; init; }
}
