using FluentValidation.Results;
using ValidationException = K7.Server.Application.Common.Exceptions.ValidationException;

namespace K7.Server.Application.Features.Collections.Services;

/// <summary>The refusals of the collection commands, answered 400 with the field they are about.</summary>
public static class CollectionRules
{
    public static ValidationException Invalid(string property, string message) =>
        new([new ValidationFailure(property, message)]);
}
