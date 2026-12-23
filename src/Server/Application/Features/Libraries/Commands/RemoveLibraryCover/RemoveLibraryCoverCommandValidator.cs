namespace K7.Server.Application.Features.Libraries.Commands.RemoveLibraryCover;

public class RemoveLibraryCoverCommandValidator : AbstractValidator<RemoveLibraryCoverCommand>
{
    public RemoveLibraryCoverCommandValidator()
    {
        RuleFor(x => x.LibraryGroupId).NotEmpty();
    }
}
