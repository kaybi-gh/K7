namespace K7.Server.Domain.Enums;

/// <summary>What keeps a series asking for its seasons on its own.</summary>
public enum SerieFollowKind
{
    /// <summary>Each season the provider announces is asked for.</summary>
    Upcoming = 1,

    /// <summary>The next season is asked for when someone nears the end of the last one the server has.</summary>
    Watching = 2
}
