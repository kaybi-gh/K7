namespace K7.Clients.Shared.UI.Components;

public sealed record StatsCover(string Name, string Detail, string? ImageUrl, string? Href);

public enum StatsCoverShape
{
    Poster,
    Square,
    Round
}
