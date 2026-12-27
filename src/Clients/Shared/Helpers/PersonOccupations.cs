using K7.Shared.Dtos.Entities.PersonRoles;

namespace K7.Clients.Shared.Helpers;

/// <summary>What someone does, read from their roles in the titles of the catalog.</summary>
public enum PersonOccupation
{
    Acting,
    Directing,
    Writing,
    Production,
    Creation,
    Music
}

public static class PersonOccupations
{
    private const int MaxCount = 3;

    /// <summary>The most frequent first. A kind of work the page has no name for is left out.</summary>
    public static IReadOnlyList<PersonOccupation> Of(IEnumerable<PersonRoleDto> roles) =>
        roles
            .Select(OccupationOf)
            .OfType<PersonOccupation>()
            .GroupBy(occupation => occupation)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key)
            .Take(MaxCount)
            .Select(group => group.Key)
            .ToList();

    private static PersonOccupation? OccupationOf(PersonRoleDto role) => role switch
    {
        ActorDto => PersonOccupation.Acting,
        MusicArtistRoleDto => PersonOccupation.Music,
        CrewMemberDto crew => crew.Department?.ToUpperInvariant() switch
        {
            "DIRECTING" => PersonOccupation.Directing,
            "WRITING" => PersonOccupation.Writing,
            "PRODUCTION" => PersonOccupation.Production,
            "CREATOR" => PersonOccupation.Creation,
            "SOUND" => PersonOccupation.Music,
            _ => null
        },
        _ => null
    };
}
