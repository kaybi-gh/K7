namespace K7.Clients.Shared.UI.Components.Discovery;

/// <summary>Where an <see cref="ExternalTitleCard"/> stands, which decides what its badge tells.</summary>
public enum ExternalTitleCardPlacement
{
    /// <summary>
    /// Among titles to discover: the badge tells what can be watched or what was asked for
    /// (available, accepted, pending, in the wishes), never that the server lacks a title.
    /// </summary>
    Discover,

    /// <summary>
    /// Among the media of the server (a person, a series, a collection): most titles are there,
    /// so the badge tells only the ones that are not, or the state of their request.
    /// </summary>
    Library
}
