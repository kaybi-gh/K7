using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class StatsCreditRankingsTests
{
    private static readonly Guid _personId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid _movieGroupId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    [Test]
    public void Render_ShouldShowOneTablePerFilledRanking_AndLinkPeopleAndStudios()
    {
        using var ctx = CreateContext();
        var stats = new WatchStatsDto
        {
            TopDirectors = [new TitleCountStatDto { Id = _personId, Name = "Jane Doe", TitleCount = 2, WatchTimeHours = 4.5 }],
            TopStudios = [new TitleCountStatDto { Id = Guid.NewGuid(), Name = "A24", TitleCount = 1, WatchTimeHours = 2 }],
            TopDecades = [new TitleCountStatDto { Name = "1990", TitleCount = 3, WatchTimeHours = 6 }]
        };

        var cut = ctx.Render<StatsCreditRankings>(p => p.Add(x => x.Stats, stats));

        cut.FindAll(".stats-table").Should().HaveCount(3);
        cut.FindAll("tr.stats-table-row--link").Should().HaveCount(2);

        cut.Find("tr.stats-table-row--link").Click();

        ctx.Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri.Should().EndWith($"/persons/{_personId}");
    }

    [Test]
    public void Render_ShouldShowNothing_WhenEveryRankingIsEmpty()
    {
        using var ctx = CreateContext();

        var cut = ctx.Render<StatsCreditRankings>(p => p.Add(x => x.Stats, new WatchStatsDto()));

        cut.Markup.Trim().Should().BeEmpty();
    }

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;

        var libraries = Substitute.For<ILibraryService>();
        libraries.GetLibraryGroupsAsync(Arg.Any<CancellationToken>())
            .Returns([new LibraryGroupDto { Id = _movieGroupId, Title = "Movies", MediaType = LibraryMediaType.Movie }]);

        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(libraries);
        return ctx;
    }
}
