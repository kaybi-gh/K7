using System.Diagnostics.Tracing;

namespace K7.Clients.MAUI.Services.Diagnostics;

/// <summary>
/// Stopping event for <c>maui profile startup</c>. The tour calls <see cref="TourComplete"/>
/// once every page and playback has run, which ends the MIBC trace.
/// </summary>
[EventSource(Name = "K7.MibcProfile")]
public sealed class MibcProfileTrace : EventSource
{
    public static readonly MibcProfileTrace Log = new();

    private MibcProfileTrace()
    {
    }

    [Event(1, Level = EventLevel.Informational)]
    public void TourComplete() => WriteEvent(1);
}
