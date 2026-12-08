using K7.Server.Domain.Enums;

namespace K7.Server.Application.Features.Collections.Commands.CreateCollection;

public class CreateCollectionCommandValidator : AbstractValidator<CreateCollectionCommand>
{
    public CreateCollectionCommandValidator()
    {
        RuleFor(v => v.Title)
            .NotEmpty()
            .MaximumLength(200);

        RuleFor(v => v.Description)
            .MaximumLength(2000)
            .When(v => v.Description is not null);

        RuleFor(v => v.VisibilityScope)
            .IsInEnum();

        RuleFor(v => v.MediaType)
            .IsInEnum()
            .When(v => v.MediaType is not null);

        RuleFor(v => v.MediaType)
            .NotNull()
            .When(v => v.RuleFilter is not null);

        RuleFor(v => v.OrderBy)
            .IsInEnum()
            .When(v => v.RuleFilter is not null);

        RuleFor(v => v.Limit)
            .GreaterThan(0)
            .LessThanOrEqualTo(1000)
            .When(v => v.Limit is not null);

        RuleFor(v => v.LibraryGroupId)
            .NotEmpty()
            .When(v => v.LibraryGroupId is not null);

        RuleFor(v => v.RuleFilter)
            .NotNull()
            .When(v => v.LibraryGroupId is not null);

        RuleFor(v => v.Kind)
            .IsInEnum();

        // Nothing that shares or computes a collection knows a title outside the catalog.
        RuleFor(v => v.RuleFilter)
            .Null()
            .WithMessage("A wish collection cannot be dynamic.")
            .When(v => v.Kind == CollectionKind.Wishes);

        RuleFor(v => v.VisibilityScope)
            .Equal(VisibilityScope.Nobody)
            .WithMessage("A wish collection is private.")
            .When(v => v.Kind == CollectionKind.Wishes);

        RuleFor(v => v.IsPublic)
            .Equal(false)
            .WithMessage("A wish collection is private.")
            .When(v => v.Kind == CollectionKind.Wishes);
    }
}
