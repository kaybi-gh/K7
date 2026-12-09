namespace K7.Server.Domain.Events;

/// <summary>
/// An account marked episodes of a series as watched by hand: one episode, a season or the
/// whole series. A play that reaches the end raises <see cref="MediaPlaybackCompletedEvent{TMedia}"/> instead.
/// </summary>
public class SerieEpisodesWatchedEvent(Guid userId, Guid serieId) : BaseEvent
{
    public Guid UserId { get; } = userId;
    public Guid SerieId { get; } = serieId;
}
