namespace K7.Server.Domain.Enums;

/// <summary>
/// How much the provider candidate retained for an album can be trusted.
/// Drives what the metadata refresh is allowed to overwrite.
/// </summary>
public enum MusicIdentificationConfidence
{
    /// <summary>No candidate at all.</summary>
    None = 0,

    /// <summary>Candidates exist but none is close enough: nothing is applied.</summary>
    Low = 1,

    /// <summary>Plausible candidate: light enrichment only (ids, cover, genres), flagged for review.</summary>
    Medium = 2,

    /// <summary>Validated candidate: full metadata, tracklist shells included.</summary>
    High = 3
}
