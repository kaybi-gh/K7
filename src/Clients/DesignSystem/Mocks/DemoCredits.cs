using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Enums;

namespace K7.Clients.DesignSystem.Mocks;

/// <summary>Episode of the next-episode-during-credits demo. The sample video lasts 10 s.</summary>
public static class DemoCredits
{
    public static readonly Guid SerieId = Guid.Parse("6f0c7a52-5c0f-4a53-9d0e-2f4f6c1f7a01");
    public static readonly Guid EpisodeId = Guid.Parse("6f0c7a52-5c0f-4a53-9d0e-2f4f6c1f7a02");

    public static readonly IReadOnlyList<MediaSegmentDto> Segments =
        [new() { Type = MediaSegmentType.Outro, StartMs = 1_500, EndMs = 9_900 }];

    /// <summary>Only <see cref="EpisodeId"/> has credits: the other demos are not affected.</summary>
    public static VideoPlayerSettingsDto Settings => new() { NextEpisodeOfferTiming = NextEpisodeOfferTiming.DuringCredits };

    public static readonly LiteSerieEpisodeDto NextEpisode = new()
    {
        Id = Guid.Parse("6f0c7a52-5c0f-4a53-9d0e-2f4f6c1f7a03"),
        SerieId = SerieId,
        SeasonNumber = 3,
        EpisodeNumber = 2,
        Title = "The One Where Nobody's Ready"
    };
}
