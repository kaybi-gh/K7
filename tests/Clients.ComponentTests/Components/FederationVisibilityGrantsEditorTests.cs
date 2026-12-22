using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Components;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Federation.Social;
using K7.Shared.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace K7.Clients.ComponentTests.Components;

[TestFixture]
public class FederationVisibilityGrantsEditorTests
{
    private static readonly Guid _alice = Guid.NewGuid();
    private static readonly Guid _bob = Guid.NewGuid();
    private static readonly Guid _gone = Guid.NewGuid();

    [Test]
    public void Targets_ShouldChangeOnlyThePickedPerson_WhenAGrantHasNoListedTarget()
    {
        using var ctx = new BunitContext();
        var reviews = Substitute.For<IReviewService>();
        reviews.GetFederationGrantTargetsAsync().ReturnsForAnyArgs([Person(_alice, "Alice"), Person(_bob, "Bob")]);
        ctx.Services.AddLocalization();
        ctx.Services.AddSingleton(reviews);
        ctx.Services.AddSingleton(Substitute.For<ISpatialNavService>());
        ctx.JSInterop.Mode = JSRuntimeMode.Loose;
        List<FederationVisibilityGrantDto> grants = [Grant(_alice), Grant(_gone)];

        var cut = ctx.Render<FederationVisibilityGrantsEditor>(p => p
            .Add(x => x.ContentType, FederationContentType.Reviews)
            .Add(x => x.Grants, grants));

        cut.FindAll("[role=option]")[1].Click();
        grants.Select(grant => grant.TargetUserId).Should().BeEquivalentTo(new Guid?[] { _alice, _bob, _gone });

        cut.FindAll("[role=option]")[0].Click();
        grants.Select(grant => grant.TargetUserId).Should().BeEquivalentTo(new Guid?[] { _bob, _gone });
    }

    private static FederationGrantTargetDto Person(Guid id, string name) =>
        new() { Kind = FederationGrantTargetKind.LocalUser, TargetUserId = id, Label = name };

    private static FederationVisibilityGrantDto Grant(Guid id) =>
        new() { ContentType = FederationContentType.Reviews, TargetUserId = id };
}
