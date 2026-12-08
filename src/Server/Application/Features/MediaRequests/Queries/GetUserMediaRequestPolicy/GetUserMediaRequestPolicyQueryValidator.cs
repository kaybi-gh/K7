namespace K7.Server.Application.Features.MediaRequests.Queries.GetUserMediaRequestPolicy;

public class GetUserMediaRequestPolicyQueryValidator : AbstractValidator<GetUserMediaRequestPolicyQuery>
{
    public GetUserMediaRequestPolicyQueryValidator()
    {
        RuleFor(x => x.UserId).NotEmpty();
    }
}
