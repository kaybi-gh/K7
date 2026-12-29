using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Clients.Shared.UI.Pages.Admin.Dialogs;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class ExploreCardDialogTests
{
    private readonly ILibraryService _libraries = Substitute.For<ILibraryService>();
    private readonly IDiscoveryService _discovery = Substitute.For<IDiscoveryService>();
    private readonly IK7DialogService _dialogs = Substitute.For<IK7DialogService>();
    private readonly IK7DialogInstance _dialog = Substitute.For<IK7DialogInstance>();

    [SetUp]
    public void SetUp()
    {
        _libraries.ClearReceivedCalls();
        _discovery.ClearReceivedCalls();
        _dialog.ClearReceivedCalls();
    }

    [Test]
    public void Submit_ShouldLeaveTheAutomaticLook_WhenNothingIsChosen()
    {
        var group = new LibraryGroupDto { Id = Guid.NewGuid(), Title = "Films", MediaType = LibraryMediaType.Movie, DefaultCoverPictureId = Guid.NewGuid(), DefaultCoverDominantColor = "#1F4A3A" };
        using var ctx = CreateContext();
        var cut = Render(ctx, group, null);

        cut.FindComponent<K7ColorPicker>().Instance.Value.Should().BeEquivalentTo("#1F4A3A");
        cut.FindAll(".k7-dialog-actions button")[1].Click();

        _dialog.Received(1).Close(Arg.Any<K7DialogResult>());
        _libraries.Received(1).UpdateLibraryGroupAsync(
            group.Id,
            Arg.Is<UpdateLibraryGroupRequest>(request => request.Title == null && request.CardColor == "" && request.ExploreTapAction == ExploreTapAction.Suggestions),
            Arg.Any<CancellationToken>());
        _libraries.DidNotReceive().RemoveLibraryGroupCoverAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Test]
    public void Submit_ShouldRemoveThePicture_WhenTheGroupGoesBackToTheAutomaticOne()
    {
        var group = new LibraryGroupDto { Id = Guid.NewGuid(), Title = "Films", MediaType = LibraryMediaType.Movie, CoverPictureId = Guid.NewGuid(), DefaultCoverPictureId = Guid.NewGuid() };
        using var ctx = CreateContext();
        var cut = Render(ctx, group, null);

        cut.FindAll("button").Single(button => button.TextContent.Trim() == "RemoveCover").Click();
        cut.FindComponent<K7CategoryCard>().Instance.ImageUrl.Should().Contain(group.DefaultCoverPictureId.ToString(), "the preview goes back to the automatic picture at once");
        cut.FindAll(".k7-dialog-actions button")[1].Click();

        _libraries.Received(1).RemoveLibraryGroupCoverAsync(group.Id, Arg.Any<CancellationToken>());
    }

    [Test]
    public void Discover_ShouldSaveTheBackdropPicked_AmongThoseOfEveryLibrary()
    {
        var backdrop = new LibraryPictureDto { Id = Guid.NewGuid(), Type = MetadataPictureType.Backdrop };
        var poster = new LibraryPictureDto { Id = Guid.NewGuid(), Type = MetadataPictureType.Poster };
        var library = new LibraryDto
        {
            Id = Guid.NewGuid(),
            Title = "Films",
            MediaType = LibraryMediaType.Movie,
            LibraryGroupId = Guid.NewGuid(),
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en"
        };
        _libraries.GetLibrariesAsync(Arg.Any<CancellationToken>()).Returns([library]);
        _libraries.GetLibraryPicturesAsync(library.Id, Arg.Any<CancellationToken>()).Returns([poster, backdrop]);
        K7DialogParameters? shown = null;
        var reference = Substitute.For<IK7DialogReference>();
        reference.Result.Returns(Task.FromResult(K7DialogResult.Ok(new CoverPickerResult { SourcePictureId = backdrop.Id })));
        _dialogs.ShowAsync<K7CoverPickerDialog>(Arg.Any<string>(), Arg.Do<K7DialogParameters?>(p => shown = p), Arg.Any<K7DialogOptions?>()).Returns(reference);
        using var ctx = CreateContext();
        var cut = Render(ctx, null, new DiscoveryCardDto());

        cut.FindAll("button").Single(button => button.TextContent.Trim() == "CoverChange").Click();
        cut.FindAll(".k7-dialog-actions button")[1].Click();

        ((List<LibraryPictureDto>)shown![nameof(K7CoverPickerDialog.Pictures)]!).Should().Equal(backdrop);
        _discovery.Received(1).UpdateDiscoveryCardAsync(
            Arg.Is<UpdateDiscoveryCardRequest>(card => card.PictureId == backdrop.Id && card.Color == null),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public void Discover_ShouldImportThePictureThenSaveItWithTheText()
    {
        var imported = Guid.NewGuid();
        var file = Substitute.For<IBrowserFile>();
        file.Name.Returns("map.jpg");
        file.OpenReadStream(Arg.Any<long>(), Arg.Any<CancellationToken>()).Returns(_ => new MemoryStream([1]));
        _libraries.GetLibrariesAsync(Arg.Any<CancellationToken>()).Returns([]);
        _discovery.UploadDiscoveryCardPictureAsync(Arg.Any<Stream>(), "map.jpg", Arg.Any<CancellationToken>()).Returns(imported);
        var reference = Substitute.For<IK7DialogReference>();
        reference.Result.Returns(Task.FromResult(K7DialogResult.Ok(new CoverPickerResult { File = file })));
        _dialogs.ShowAsync<K7CoverPickerDialog>(Arg.Any<string>(), Arg.Any<K7DialogParameters?>(), Arg.Any<K7DialogOptions?>()).Returns(reference);
        using var ctx = CreateContext();
        var cut = Render(ctx, null, new DiscoveryCardDto { Description = "Our picks" });

        cut.Find(".k7-category-card__desc").TextContent.Should().Be("Our picks");
        cut.FindAll("button").Single(button => button.TextContent.Trim() == "CoverChange").Click();
        cut.FindAll(".k7-dialog-actions button")[1].Click();

        _discovery.Received(1).UpdateDiscoveryCardAsync(
            Arg.Is<UpdateDiscoveryCardRequest>(card => card.PictureId == imported && card.Description == "Our picks"),
            Arg.Any<CancellationToken>());
    }

    private IRenderedComponent<ExploreCardDialog> Render(BunitContext ctx, LibraryGroupDto? group, DiscoveryCardDto? card) =>
        ctx.Render<ExploreCardDialog>(p => p
            .AddCascadingValue(_dialog)
            .Add(d => d.Group, group)
            .Add(d => d.DiscoveryCard, card));

    private BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(_libraries);
        ctx.Services.AddSingleton(_discovery);
        ctx.Services.AddSingleton(_dialogs);
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(Substitute.For<IDeviceService>());
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<IMediaCardContextMenuService>());
        return ctx;
    }
}
