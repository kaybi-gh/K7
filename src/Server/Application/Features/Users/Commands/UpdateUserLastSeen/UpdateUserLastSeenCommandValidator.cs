namespace K7.Server.Application.Features.Users.Commands.UpdateUserLastSeen;

public class UpdateUserLastSeenCommandValidator : AbstractValidator<UpdateUserLastSeenCommand>
{
    public UpdateUserLastSeenCommandValidator()
    {
        RuleFor(x => x.IdentityUserId).NotEmpty();
    }
}
