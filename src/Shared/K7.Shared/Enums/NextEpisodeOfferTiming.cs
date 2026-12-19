namespace K7.Shared.Enums;

/// <summary>When the video player offers the next episode.</summary>
public enum NextEpisodeOfferTiming
{
    /// <summary>Once the episode has ended, on the full-screen offer.</summary>
    EndOfEpisode,

    /// <summary>As soon as the detected outro starts, on a small card over the video.</summary>
    DuringCredits
}
