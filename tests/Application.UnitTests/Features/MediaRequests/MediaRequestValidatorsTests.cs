using K7.Server.Application.Features.MediaRequests.Commands.ApproveMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.DeleteMediaRequest;
using K7.Server.Application.Features.MediaRequests.Commands.UnfollowArtist;
using K7.Server.Application.Features.Watchlist.Commands.RemoveWatchlistItem;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

[TestFixture]
public class MediaRequestValidatorsTests
{
    [Test]
    public void Approve_ShouldRefuseARequestWithoutIdentifier()
    {
        var validator = new ApproveMediaRequestCommandValidator();

        validator.Validate(new ApproveMediaRequestCommand(Guid.Empty)).IsValid.Should().BeFalse();
        validator.Validate(new ApproveMediaRequestCommand(Guid.NewGuid())).IsValid.Should().BeTrue();
    }

    [Test]
    public void Delete_ShouldRefuseARequestWithoutIdentifier()
    {
        var validator = new DeleteMediaRequestCommandValidator();

        validator.Validate(new DeleteMediaRequestCommand(Guid.Empty)).IsValid.Should().BeFalse();
        validator.Validate(new DeleteMediaRequestCommand(Guid.NewGuid())).IsValid.Should().BeTrue();
    }

    [Test]
    public void Unfollow_ShouldRefuseARequestWithoutIdentifier()
    {
        var validator = new UnfollowArtistCommandValidator();

        validator.Validate(new UnfollowArtistCommand(Guid.Empty)).IsValid.Should().BeFalse();
        validator.Validate(new UnfollowArtistCommand(Guid.NewGuid())).IsValid.Should().BeTrue();
    }

    [TestCase("", false)]
    [TestCase("603", true)]
    public void RemoveFromWatchlist_ShouldRefuseATitleWithoutIdentifier(string externalId, bool valid)
    {
        var validator = new RemoveWatchlistItemCommandValidator();

        validator.Validate(new RemoveWatchlistItemCommand(MediaType.Movie, externalId)).IsValid.Should().Be(valid);
        validator.Validate(new RemoveWatchlistItemCommand(MediaType.Movie, new string('1', 65))).IsValid.Should().BeFalse();
    }
}
