using K7.Shared.Diagnostics;

namespace K7.Server.Application.UnitTests.Diagnostics;

public class DiagnosticLogWindowTests
{
    [Test]
    public void Extract_ShouldKeepLinesInsideTheWindow_AndTheirContinuation()
    {
        var until = new DateTimeOffset(2026, 11, 27, 18, 0, 0, TimeSpan.Zero);
        var text = """
            2026-11-27 17:00:00.000 +00:00 [INF] too old
            2026-11-27 17:40:00.000 +00:00 [ERR] boom
            System.InvalidOperationException: boom
            2026-11-27 18:30:00.000 +00:00 [INF] later
            """;

        var excerpt = DiagnosticLogWindow.Extract(text, until, TimeSpan.FromMinutes(30), 100_000);

        excerpt.Should().Contain("boom");
        excerpt.Should().Contain("InvalidOperationException");
        excerpt.Should().NotContain("too old");
        excerpt.Should().NotContain("later");
    }

    [Test]
    public void Extract_ShouldKeepTheNewestBytes_WhenTheWindowIsLarge()
    {
        var until = new DateTimeOffset(2026, 11, 27, 18, 0, 0, TimeSpan.Zero);
        var text = """
            2026-11-27 17:40:00.000 +00:00 [INF] aaaaaaaaaa
            2026-11-27 17:50:00.000 +00:00 [INF] bbbbbbbbbb
            """;

        var excerpt = DiagnosticLogWindow.Extract(text, until, TimeSpan.FromMinutes(30), 40);

        excerpt.Should().Contain("bbbbbbbbbb");
        excerpt.Should().NotContain("aaaaaaaaaa");
    }
}
