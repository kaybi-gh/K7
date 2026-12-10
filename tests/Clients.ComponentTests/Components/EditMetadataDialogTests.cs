using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Shared.Dtos.Entities;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Requests;
using K7.Shared.Extensions;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Clients.ComponentTests.Components;

/// <summary>A field the server refuses in the metadata editor shows under the field, the dialog open.</summary>
[TestFixture]
public class EditMetadataDialogTests
{
    private IMediaService _medias = null!;
    private IK7Snackbar _snackbar = null!;
    private IK7DialogInstance _dialog = null!;

    private BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _medias = Substitute.For<IMediaService>();
        _snackbar = Substitute.For<IK7Snackbar>();
        _dialog = Substitute.For<IK7DialogInstance>();
        ctx.Services.AddSingleton(_medias);
        ctx.Services.AddSingleton(_snackbar);
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.Services.AddSingleton(new K7HubClient(NullLogger<K7HubClient>.Instance));
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));
        return ctx;
    }

    private IRenderedComponent<EditMetadataDialog> Render(BunitContext ctx, params (string Provider, string Value)[] ids) =>
        ctx.Render<EditMetadataDialog>(p => p
            .AddCascadingValue(_dialog)
            .Add(d => d.Media, new MovieDto
            {
                Id = Guid.NewGuid(),
                Title = "The Matrix",
                ExternalIds = [.. ids.Select(id => new ExternalIdDto { ProviderName = id.Provider, Value = id.Value })]
            }));

    private static void Save(IRenderedComponent<EditMetadataDialog> cut) =>
        cut.FindAll("button").Single(b => b.TextContent.Trim() == "Save").Click();

    [Test]
    public void Save_ShouldShowTheErrorUnderTheTmdbId_WhenTheServerRefusesIt()
    {
        using var ctx = CreateContext();
        _medias.UpdateMediaMetadataAsync(Arg.Any<Guid>(), Arg.Any<UpdateMediaMetadataRequest>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new K7ValidationException(
                "A TMDb id is a positive number.",
                new Dictionary<string, string[]> { ["ExternalIds[1].Value"] = ["A TMDb id is a positive number."] })));
        var cut = Render(ctx, ("imdb", "tt0133093"), ("tmdb", "tt0133093"));

        Save(cut);

        cut.WaitForAssertion(() => cut.FindAll("[data-testid='external-id-error']").Should().ContainSingle()
            .Which.TextContent.Should().Be("TmdbIdNotNumber"));
        _dialog.DidNotReceive().Close(Arg.Any<K7DialogResult>());
        _snackbar.DidNotReceive().Add(Arg.Any<string>(), Arg.Any<K7Severity>());
    }

    [Test]
    public void Save_ShouldCloseTheDialog_AndShowNoError_WhenTheServerAccepts()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx, ("tmdb", "603"));

        Save(cut);

        cut.WaitForAssertion(() => _dialog.Received(1).Close(Arg.Any<K7DialogResult>()));
        cut.FindAll("[data-testid='external-id-error']").Should().BeEmpty();
    }
}
