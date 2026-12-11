using K7.Clients.Shared.UI.Pages.MySpace;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Pages;

/// <summary>"My requests" left My Space: its former address still leads to it.</summary>
[TestFixture]
public class MySpaceRequestsRedirectTests
{
    [TestCase(null, "", "/requests")]
    [TestCase(null, "?kind=issues", "/requests?kind=issues")]
    [TestCase("request-42", "", "/requests/request-42")]
    [TestCase("request-42", "?status=failed", "/requests/request-42?status=failed")]
    public void Target_ShouldKeepTheLineAndTheQuery(string? itemKey, string query, string expected) =>
        MySpaceRequestsRedirect.Target(itemKey, query).Should().Be(expected);

    [Test]
    public void Render_ShouldReplaceTheFormerAddress_WhenALinkStillUsesIt()
    {
        using var ctx = new BunitContext();
        var navigation = ctx.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("/my-space/requests/request-42?kind=issues");

        ctx.Render<MySpaceRequestsRedirect>(p => p.Add(c => c.ItemKey, "request-42"));

        navigation.Uri.Should().Be("http://localhost/requests/request-42?kind=issues");
    }
}
