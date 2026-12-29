using System.Globalization;
using K7.Clients.Shared.Enums;
using K7.Clients.Shared.UI.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7ListSkeletonTests
{
    [Test]
    public void Render_ShouldPaintTheLinesWithOneElement_WhenAList()
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<K7ListSkeleton>(p => p.Add(x => x.Mode, BrowseViewMode.List).Add(x => x.RowHeight, 84f));

        cut.FindAll(".k7-list-skeleton *").Should().HaveCount(1);
        cut.Find(".k7-list-skeleton").GetAttribute("style").Should().Contain("--line-height: 84px");
    }

    [Test]
    public void Render_ShouldDrawThreeRows_WhenTheColumnsAreLimited()
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<K7ListSkeleton>(p => p.Add(x => x.MaxColumnCount, 6));

        cut.FindAll(".k7-list-skeleton__tile").Should().HaveCount(18);
    }

    [Test]
    [SetCulture("fr-FR")]
    public void Render_ShouldWriteCssNumbers_WhateverTheLanguage()
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<K7ListSkeleton>(p => p.Add(x => x.AspectRatio, 1.5f));

        CultureInfo.CurrentCulture.Name.Should().Be("fr-FR");
        cut.Find(".k7-list-skeleton").GetAttribute("style").Should().Contain("--tile-box: 0.6").And.NotContain("0,6");
    }

    [Test]
    public void ResultCount_ShouldNotSayZero_WhileLoading()
    {
        using var ctx = new BunitContext();
        ctx.Services.AddLogging();
        ctx.Services.AddLocalization();

        var cut = ctx.Render<K7ResultCount>(p => p.Add(x => x.Count, 0).Add(x => x.Loading, true));

        cut.Find(".k7-result-count").ClassList.Should().Contain("k7-result-count--loading");
        cut.Markup.Should().NotContain(">0");
    }
}
