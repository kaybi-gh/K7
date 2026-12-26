namespace K7.Shared.Dtos;
public sealed record IndexedFileStreamUri
{
    public required Uri Uri { get; set; }
    public required string MimeType { get; set; }
    public StreamDecisionDto? StreamDecision { get; set; }

    /// <summary>
    /// False when the library or the account does not allow re-encoding the picture: only the original quality
    /// can be offered.
    /// </summary>
    public bool VideoTranscodingAllowed { get; set; } = true;
}
