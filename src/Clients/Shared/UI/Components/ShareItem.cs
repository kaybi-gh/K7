namespace K7.Clients.Shared.UI.Components;

/// <param name="Tone">Colour kept whatever the rank of the share, from 1 to 4. By rank when there is none.</param>
public sealed record ShareItem(
    string Label,
    double Value,
    string? FlagCountryCode = null,
    int? Tone = null);
