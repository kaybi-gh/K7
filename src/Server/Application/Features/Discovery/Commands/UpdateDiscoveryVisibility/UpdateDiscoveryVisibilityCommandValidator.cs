using K7.Shared.Dtos.Discovery;

namespace K7.Server.Application.Features.Discovery.Commands.UpdateDiscoveryVisibility;

public class UpdateDiscoveryVisibilityCommandValidator : AbstractValidator<UpdateDiscoveryVisibilityCommand>
{
    public UpdateDiscoveryVisibilityCommandValidator()
    {
        RuleFor(x => x.Visibility).NotNull();
        RuleFor(x => x.Visibility.HiddenKinds)
            .Must(kinds => kinds!.Count <= MediaRequestRights.Discover.Count && kinds.All(kind => MediaRequestRights.Discover.Contains(kind)))
            .When(x => x.Visibility?.HiddenKinds is not null)
            .WithMessage("Unknown kind of Discover.");
    }
}
