namespace K7.Clients.Shared.Models;

public enum MediaCardRelatedKind
{
    Series,
    Season,
    Album,
    Artist
}

/// <param name="Name">Name of the page, when the source knows it.</param>
/// <param name="SeasonNumber">Only for a season: its name is written in the language of the client.</param>
public sealed record MediaCardRelatedLink(MediaCardRelatedKind Kind, string Href, string? Name = null, int? SeasonNumber = null);
