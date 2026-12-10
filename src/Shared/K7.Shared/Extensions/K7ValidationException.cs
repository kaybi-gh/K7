using System.Net;

namespace K7.Shared.Extensions;

/// <summary>
/// A 400 answer of the server that names the fields it refused, each with its messages (the
/// keys are the names of the fields of the request, as "ExternalIds[0].Value").
/// </summary>
public sealed class K7ValidationException(string message, IReadOnlyDictionary<string, string[]> errors)
    : HttpRequestException(message, null, HttpStatusCode.BadRequest)
{
    public IReadOnlyDictionary<string, string[]> Errors { get; } = errors;
}
