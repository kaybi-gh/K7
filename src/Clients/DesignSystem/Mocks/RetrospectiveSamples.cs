using K7.Shared.Dtos;
using K7.Shared.Enums;

namespace K7.Clients.DesignSystem.Mocks;

/// <summary>A year of made-up listening and watching for the catalog.</summary>
public static class RetrospectiveSamples
{
    public static RetrospectiveDto Year(string? ownerDisplayName = null) => new()
    {
        From = new DateOnly(2025, 1, 1),
        To = new DateOnly(2025, 12, 31),
        Year = 2025,
        OwnerDisplayName = ownerDisplayName,
        TotalHours = 412,
        TotalPlays = 5230,
        UniqueItems = 1840,
        ActiveDays = 287,
        LongestStreakDays = 41,
        BusiestDay = new RetrospectiveDayDto { Date = new DateOnly(2025, 11, 2), Hours = 9.5, Plays = 64 },
        PlaysByHour = [12, 6, 3, 1, 0, 2, 18, 96, 210, 260, 240, 220, 190, 230, 280, 300, 340, 420, 520, 610, 560, 380, 190, 60],
        PlaysByDayOfWeek = [640, 610, 700, 690, 820, 980, 790],
        Months = Enumerable.Range(1, 12).Select(month => new RetrospectiveMonthDto
        {
            Year = 2025,
            Month = month,
            Hours = new[] { 28, 22, 31, 30, 26, 35, 44, 38, 29, 41, 52, 36 }[month - 1],
            Plays = 400,
            TopTrack = Item("November Rain", "Guns N' Roses", "november", 48)
        }).ToList(),
        Music = new RetrospectiveMusicDto
        {
            Hours = 268,
            Plays = 4720,
            UniqueTracks = 1610,
            UniqueArtists = 214,
            DiscoveredTracks = 530,
            TopTracks =
            [
                Item("Weird Fishes", "Radiohead", "fishes", 142),
                Item("Texas Sun", "Khruangbin", "texas", 118),
                Item("Nikes", "Frank Ocean", "nikes", 97),
                Item("Pink + White", "Frank Ocean", "pink", 91),
                Item("Dreams", "Fleetwood Mac", "dreams", 84)
            ],
            TopArtists =
            [
                Item("Radiohead", null, "radiohead", 610),
                Item("Khruangbin", null, "khruangbin", 420),
                Item("Frank Ocean", null, "ocean", 388),
                Item("Fleetwood Mac", null, "fleetwood", 240),
                Item("Daft Punk", null, "daft", 205)
            ],
            TopAlbums = [Item("In Rainbows", "Radiohead", "rainbows", 310)],
            TopGenres =
            [
                new RetrospectiveShareDto { Name = "Alternative", PlayCount = 1700, Percent = 36 },
                new RetrospectiveShareDto { Name = "Funk", PlayCount = 1040, Percent = 22 },
                new RetrospectiveShareDto { Name = "R&B", PlayCount = 850, Percent = 18 },
                new RetrospectiveShareDto { Name = "Electronic", PlayCount = 570, Percent = 12 }
            ],
            TopDecades =
            [
                new RetrospectiveShareDto { Name = "2010", PlayCount = 2100, Percent = 44 },
                new RetrospectiveShareDto { Name = "2000", PlayCount = 1300, Percent = 28 },
                new RetrospectiveShareDto { Name = "1970", PlayCount = 700, Percent = 15 }
            ],
            MostRepeated = new RetrospectiveRepeatDto
            {
                Track = Item("Weird Fishes", "Radiohead", "fishes", 142),
                Date = new DateOnly(2025, 3, 14),
                PlayCount = 17
            },
            LateNightTrack = Item("Nikes", "Frank Ocean", "nikes", 31)
        },
        Video = new RetrospectiveVideoDto
        {
            Hours = 144,
            Movies = 38,
            Episodes = 126,
            Series = 9,
            SharedPercent = 32,
            AverageReleaseYear = 2011,
            TopMovies =
            [
                Item("Interstellar", "2014", "interstellar", 3, 8.5),
                Item("Arrival", "2016", "arrival", 2, 3.9),
                Item("Heat", "1995", "heat", 2, 5.6)
            ],
            TopSeries =
            [
                Item("Severance", null, "severance", 19, 16),
                Item("The Bear", null, "bear", 28, 14),
                Item("Dark", null, "dark", 26, 22)
            ],
            TopGenres =
            [
                new RetrospectiveShareDto { Name = "Science fiction", PlayCount = 52, Percent = 32 },
                new RetrospectiveShareDto { Name = "Drama", PlayCount = 44, Percent = 27 },
                new RetrospectiveShareDto { Name = "Thriller", PlayCount = 30, Percent = 18 }
            ],
            TopDirectors =
            [
                new TitleCountStatDto { Name = "Denis Villeneuve", TitleCount = 5 },
                new TitleCountStatDto { Name = "Christopher Nolan", TitleCount = 4 },
                new TitleCountStatDto { Name = "Michael Mann", TitleCount = 3 }
            ],
            TopActors =
            [
                new TitleCountStatDto { Name = "Amy Adams", TitleCount = 4 },
                new TitleCountStatDto { Name = "Adam Scott", TitleCount = 3 }
            ],
            BiggestBinge = new RetrospectiveBingeDto
            {
                Serie = Item("Dark", null, "dark", 26, 22),
                Date = new DateOnly(2025, 11, 2),
                Episodes = 8
            }
        },
        Taste = new RetrospectiveTasteDto
        {
            UsualMusicGenres = ["Alternative", "Funk"],
            UsualVideoGenres = ["Science fiction", "Drama"]
        },
        Personality = RetrospectivePersonality.NightOwl,
        Distinctions = ownerDisplayName is null ? [RetrospectiveDistinction.Critic, RetrospectiveDistinction.Generous] : [],
        Reviews = ownerDisplayName is not null
            ? null
            : new RetrospectiveReviewsDto
            {
                Ratings = 64,
                Reviews = 14,
                AverageStars = 4.3,
                Highest = new RetrospectiveRatedGroupDto
                {
                    Stars = 5,
                    Count = 9,
                    Items =
                    [
                        Item("Dune: Part Two", null, "dune", 0),
                        Item("OK Computer", "Radiohead", "okcomputer", 0),
                        Item("Severance", null, "severance", 0)
                    ]
                },
                Lowest = new RetrospectiveRatedGroupDto
                {
                    Stars = 0.5,
                    Count = 1,
                    Items = [Item("Madame Web", null, "madameweb", 0)]
                }
            },
        Facts = new[]
        {
            new RetrospectiveFactDto { Kind = RetrospectiveFactKind.OnlyOne, Item = Item("Khruangbin", null, "khruangbin", 212), Value = 212 },
            new RetrospectiveFactDto
            {
                Kind = RetrospectiveFactKind.Obsession,
                Item = Item("In Rainbows", "Radiohead", "inrainbows", 38),
                Value = 38,
                OtherValue = 9,
                Date = new DateOnly(2025, 4, 12)
            },
            new RetrospectiveFactDto { Kind = RetrospectiveFactKind.SerieCompleted, Item = Item("Severance", null, "severance", 19), Value = 19 },
            new RetrospectiveFactDto
            {
                Kind = RetrospectiveFactKind.TimeTravel,
                Item = Item("12 Angry Men", null, "angrymen", 1),
                OtherItem = Item("Dune: Part Two", null, "dune", 1),
                Value = 1957,
                OtherValue = 2024
            },
            new RetrospectiveFactDto
            {
                Kind = RetrospectiveFactKind.Bookends,
                Item = Item("November Rain", "Guns N' Roses", "november", 1),
                Date = new DateOnly(2025, 1, 1)
            }
        }.Where(fact => ownerDisplayName is null || fact.Kind != RetrospectiveFactKind.OnlyOne).ToList(),
        ServerRank = new RetrospectiveServerRankDto { Percentile = 10 }
    };

    private static RetrospectiveItemDto Item(string name, string? subtitle, string seed, int plays, double hours = 0) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Subtitle = subtitle,
        ImageUrl = $"https://picsum.photos/seed/{seed}/400/400",
        PlayCount = plays,
        Hours = hours
    };
}
