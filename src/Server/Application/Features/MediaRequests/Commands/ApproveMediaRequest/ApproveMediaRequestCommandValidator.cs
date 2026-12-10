namespace K7.Server.Application.Features.MediaRequests.Commands.ApproveMediaRequest;

public class ApproveMediaRequestCommandValidator : AbstractValidator<ApproveMediaRequestCommand>
{
    public ApproveMediaRequestCommandValidator()
    {
        RuleFor(x => x.Id).NotEmpty();
        RuleFor(x => x.LibraryId).NotEqual(Guid.Empty).When(x => x.LibraryId is not null);
        RuleFor(x => x.QualityProfileId).GreaterThan(0).When(x => x.QualityProfileId is not null);
    }
}
