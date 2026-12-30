using System.Globalization;
using AwesomeAssertions;
using Bunit;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NUnit.Framework;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class ConfirmDeleteUserDialogTests
{
    [TestCase("fr", "Voulez-vous vraiment supprimer Living room ?", "Supprimer")]
    [TestCase("en", "Do you really want to delete Living room?", "Delete")]
    public void Render_ShouldNameWhatIsDeleted_InTheLanguageOfTheUser(string culture, string message, string action)
    {
        var previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
        try
        {
            using var ctx = new BunitContext();
            ctx.Services.AddLogging();
            ctx.Services.AddLocalization(options => options.ResourcesPath = "Resources");

            var cut = ctx.Render<ConfirmDeleteUserDialog>(p => p
                .AddCascadingValue(Substitute.For<IK7DialogInstance>())
                .Add(x => x.DisplayName, "Living room"));

            cut.Find(".k7-dialog-content").TextContent.Trim().Should().StartWith(message);
            cut.Find("strong").TextContent.Should().Be("Living room");
            cut.Find(".k7-btn--error").TextContent.Trim().Should().Be(action);
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }
}
