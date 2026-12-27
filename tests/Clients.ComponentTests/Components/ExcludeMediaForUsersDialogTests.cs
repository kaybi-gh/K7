using K7.Clients.ComponentTests.Discovery;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.UI.Components.Dialogs;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Users;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class ExcludeMediaForUsersDialogTests
{
    private readonly Guid _mediaId = Guid.NewGuid();
    private readonly Guid _adminId = Guid.NewGuid();
    private readonly Guid _otherId = Guid.NewGuid();
    private IUserAdminService _users = null!;
    private IK7DialogInstance _dialog = null!;

    private static UserDto User(Guid id, string name) => new()
    {
        Id = id,
        UserName = name,
        Role = "User",
        Created = DateTimeOffset.UnixEpoch,
        IsActive = true,
        IsGuest = false,
        HasPin = false,
        CapabilityOverrides = [],
        LibraryExclusions = [],
        MediaExclusions = []
    };

    private BunitContext CreateContext()
    {
        var ctx = new BunitContext();
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        _users = Substitute.For<IUserAdminService>();
        _dialog = Substitute.For<IK7DialogInstance>();
        var admin = User(_adminId, "Ada");
        _users.GetCurrentUserAsync(Arg.Any<CancellationToken>()).Returns(admin);
        _users.GetUsersAsync(Arg.Any<CancellationToken>()).Returns([admin, User(_otherId, "Bob")]);
        ctx.Services.AddSingleton(_users);
        ctx.Services.AddSingleton(Substitute.For<IK7ServerService>());
        ctx.Services.AddSingleton(Substitute.For<IK7Snackbar>());
        ctx.Services.AddSingleton(typeof(IStringLocalizer<>), typeof(EchoLocalizer<>));
        return ctx;
    }

    private IRenderedComponent<ExcludeMediaForUsersDialog> Render(BunitContext ctx) =>
        ctx.Render<ExcludeMediaForUsersDialog>(p => p
            .AddCascadingValue(_dialog)
            .Add(d => d.MediaId, _mediaId)
            .Add(d => d.MediaTitle, "Dune"));

    private static void Save(IRenderedComponent<ExcludeMediaForUsersDialog> cut) =>
        cut.FindAll(".k7-dialog-actions button").Last().Click();

    [Test]
    public void Self_ShouldHaveItsOwnLine_LeftToTheCaller()
    {
        using var ctx = CreateContext();
        var cut = Render(ctx);
        cut.WaitForAssertion(() => cut.FindAll(".exclude-users-dialog__list .exclude-users-dialog__name")
            .Select(n => n.TextContent).Should().Equal("Bob"));

        cut.Find(".exclude-users-dialog__self .k7-checkbox-list__row").Click();
        Save(cut);

        _dialog.Received(1).Close(Arg.Is<K7DialogResult>(r =>
            r.Data is ExcludeMediaForUsersDialog.Changes && (ExcludeMediaForUsersDialog.Changes)r.Data == new ExcludeMediaForUsersDialog.Changes(false, true)));
        _users.DidNotReceive().UpdateUserMediaExclusionsAsync(Arg.Any<Guid>(), Arg.Any<UpdateUserMediaExclusionsRequest>(), Arg.Any<CancellationToken>());
    }
}
