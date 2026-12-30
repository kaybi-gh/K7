using K7.Server.Application.Features.Scrobbling.Services;

namespace K7.Server.Application.Features.Scrobbling.Commands.UpdateUserScrobblerAccount;

public class UpdateUserScrobblerAccountCommandValidator : AbstractValidator<UpdateUserScrobblerAccountCommand>
{
    public UpdateUserScrobblerAccountCommandValidator()
    {
        // Both are null when they do not change, and for the destinations that have none.
        RuleFor(v => v.Request.Url)
            .Must(url => ScrobbleWebhookTarget.ParseUrl(url) is not null)
            .When(v => v.Request.Url is not null)
            .WithMessage(ScrobbleWebhookTarget.InvalidUrlMessage);

        RuleFor(v => v.Request.Method)
            .Must(method => ScrobbleWebhookTarget.ParseMethod(method) is not null)
            .WithMessage(ScrobbleWebhookTarget.InvalidMethodMessage);
    }
}
