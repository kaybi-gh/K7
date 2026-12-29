namespace K7.Server.Application.Features.Discovery.Commands.UpdateDiscoveryCard;

public class UpdateDiscoveryCardCommandValidator : AbstractValidator<UpdateDiscoveryCardCommand>
{
    public UpdateDiscoveryCardCommandValidator()
    {
        RuleFor(v => v.Color)
            .Matches("^#[0-9a-fA-F]{6}$")
            .When(v => v.Color is not null);
        RuleFor(v => v.Description).MaximumLength(2000);
    }
}
