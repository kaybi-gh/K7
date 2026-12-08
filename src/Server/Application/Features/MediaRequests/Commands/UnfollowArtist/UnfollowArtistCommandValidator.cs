namespace K7.Server.Application.Features.MediaRequests.Commands.UnfollowArtist;

public class UnfollowArtistCommandValidator : AbstractValidator<UnfollowArtistCommand>
{
    public UnfollowArtistCommandValidator()
    {
        RuleFor(x => x.RequestId).NotEmpty();
    }
}
