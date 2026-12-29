namespace K7.Server.Application.Features.Discovery.Commands.UploadDiscoveryCardPicture;

public class UploadDiscoveryCardPictureCommandValidator : AbstractValidator<UploadDiscoveryCardPictureCommand>
{
    public UploadDiscoveryCardPictureCommandValidator() =>
        RuleFor(v => v.FileName).NotEmpty().MaximumLength(500);
}
