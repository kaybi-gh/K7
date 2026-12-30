using K7.Server.Application.Features.Scrobbling.Services;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Scrobbling.Commands.CreateUserScrobblerAccount;

public class CreateUserScrobblerAccountCommandValidator : AbstractValidator<CreateUserScrobblerAccountCommand>
{
    public CreateUserScrobblerAccountCommandValidator()
    {
        When(v => Enum.TryParse<ScrobblerProvider>(v.Request.Provider, out var provider)
            && provider == ScrobblerProvider.Webhook, () =>
        {
            RuleFor(v => v.Request.Url)
                .Must(url => ScrobbleWebhookTarget.ParseUrl(url) is not null)
                .WithMessage(ScrobbleWebhookTarget.InvalidUrlMessage);

            RuleFor(v => v.Request.Method)
                .Must(method => ScrobbleWebhookTarget.ParseMethod(method) is not null)
                .WithMessage(ScrobbleWebhookTarget.InvalidMethodMessage);
        });
    }
}
