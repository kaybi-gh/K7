using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace K7.Shared.Extensions;

public static class HttpResponseMessageExtensions
{
    public static async Task EnsureSuccessWithDetailsAsync(this HttpResponseMessage response, CancellationToken cancellationToken = default)
    {
        if (response.IsSuccessStatusCode)
            return;

        var problem = await TryReadProblemAsync(response, cancellationToken);
        if (problem?.Errors is { Count: > 0 } errors)
        {
            var messages = errors
                .SelectMany(kvp => kvp.Value)
                .Where(m => !string.IsNullOrWhiteSpace(m));
            var message = string.Join(Environment.NewLine, messages);
            if (response.StatusCode == System.Net.HttpStatusCode.BadRequest)
                throw new K7ValidationException(message, errors);

            throw new HttpRequestException(message, null, response.StatusCode);
        }

        var detail = problem?.Detail ?? problem?.Title;
        if (!string.IsNullOrEmpty(detail))
            throw new HttpRequestException(detail, null, response.StatusCode);

        response.EnsureSuccessStatusCode();
    }

    private static async Task<ProblemDetailsLite?> TryReadProblemAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return await response.Content.ReadFromJsonAsync(ProblemDetailsJsonContext.Default.ProblemDetailsLite, cancellationToken);
        }
        catch
        {
            return null;
        }
    }

    internal sealed class ProblemDetailsLite
    {
        public string? Title { get; set; }
        public string? Detail { get; set; }
        public Dictionary<string, string[]>? Errors { get; set; }
    }
}

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(HttpResponseMessageExtensions.ProblemDetailsLite))]
internal sealed partial class ProblemDetailsJsonContext : JsonSerializerContext
{
}
