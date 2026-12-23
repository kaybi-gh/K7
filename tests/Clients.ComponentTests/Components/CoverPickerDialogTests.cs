using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities;
using K7.Shared.Interfaces;
using AngleSharp.Dom;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class CoverPickerDialogTests
{
    [Test]
    public void Picture_ShouldBeReachableAndConfirm_WhenItIsPressedTwice()
    {
        var dialog = Substitute.For<IK7DialogInstance>();
        using var ctx = CreateContext();
        var picture = new LibraryPictureDto { Id = Guid.NewGuid(), Type = MetadataPictureType.Poster, MediaTitle = "Alien" };
        var cut = ctx.Render<K7CoverPickerDialog>(p => p.AddCascadingValue(dialog).Add(d => d.Pictures, [picture]));

        // The grid waits for a measure the test has no browser for: its template is rendered alone.
        var template = cut.FindComponent<K7VirtualGrid<LibraryPictureDto>>().Instance.ItemTemplate!;
        IElement Tile() => ctx.Render(template(picture)).Find("button");

        Tile().ClassList.Should().Contain("focusable");
        Tile().GetAttribute("aria-pressed").Should().Be("false");
        Tile().Click();
        Tile().GetAttribute("aria-pressed").Should().Be("true");
        dialog.DidNotReceive().Close(Arg.Any<K7DialogResult>());

        Tile().Click();

        dialog.Received(1).Close(Arg.Is<K7DialogResult>(result => ((CoverPickerResult)result.Data!).SourcePictureId == picture.Id));
    }

    [Test]
    public void File_ShouldStayReadable_WhenTheDialogIsClosed()
    {
        K7DialogResult? closed = null;
        var dialog = Substitute.For<IK7DialogInstance>();
        dialog.When(d => d.Close(Arg.Any<K7DialogResult>())).Do(call => closed = call.Arg<K7DialogResult>());
        using var ctx = CreateContext();
        var cut = ctx.Render<K7CoverPickerDialog>(p => p.AddCascadingValue(dialog));

        cut.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("content", "cover.png", contentType: "image/png"));
        cut.FindAll(".k7-dialog-actions button")[1].Click();

        cut.WaitForAssertion(() => closed.Should().NotBeNull());
        var file = ((CoverPickerResult)closed!.Data!).File!;
        file.Should().BeOfType<BufferedBrowserFile>("the file of the browser is gone with the dialog");
        file.Name.Should().Be("cover.png");
        using var reader = new StreamReader(file.OpenReadStream());
        reader.ReadToEnd().Should().Be("content");
    }

    private static BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        return ctx;
    }
}
