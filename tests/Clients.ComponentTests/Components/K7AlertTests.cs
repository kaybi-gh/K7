using AwesomeAssertions;
using Bunit;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using NUnit.Framework;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class K7AlertTests
{
    [TestCase(K7Severity.Info, "info", "ph-info", "status")]
    [TestCase(K7Severity.Success, "success", "ph-check-circle", "status")]
    [TestCase(K7Severity.Warning, "warning", "ph-warning", "alert")]
    [TestCase(K7Severity.Error, "error", "ph-warning-circle", "alert")]
    public void Render_ShouldShowTheIconAndTheRoleOfItsTone(K7Severity severity, string tone, string icon, string role)
    {
        using var ctx = new BunitContext();

        var cut = ctx.Render<K7Alert>(p => p.Add(x => x.Severity, severity).AddChildContent("Message"));

        var alert = cut.Find(".k7-alert");
        alert.ClassList.Should().Contain($"k7-alert--{tone}");
        alert.GetAttribute("role").Should().Be(role);
        alert.TextContent.Trim().Should().Be("Message");
        cut.FindAll("i").Should().ContainSingle().Which.ClassList.Should().Contain(icon);
    }
}
