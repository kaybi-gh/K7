using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.MediaRequests.Commands.CreateMediaRequest;

public class CreateMediaRequestCommandValidator : AbstractValidator<CreateMediaRequestCommand>
{
    public CreateMediaRequestCommandValidator()
    {
        RuleFor(x => x.MediaType).Must(t => t is MediaType.Movie or MediaType.Serie);
        RuleFor(x => x.ExternalId).NotEmpty().MaximumLength(64);
    }
}
