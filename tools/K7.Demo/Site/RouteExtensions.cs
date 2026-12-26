using System.Text.Json.Nodes;
using Microsoft.Playwright;

namespace K7.Demo.Site;

internal static class RouteExtensions
{
    public static Task JsonAsync(this IRoute route, JsonNode json) =>
        route.FulfillAsync(new() { ContentType = "application/json", Body = json.ToJsonString() });

    /// <summary>Lets the server answer, then changes its answer. An error goes through as it is.</summary>
    public static async Task EditAsync(this IRoute route, Action<JsonNode> edit)
    {
        try
        {
            var response = await route.FetchAsync();
            var json = response.Ok ? JsonNode.Parse(await response.TextAsync()) : null;
            if (json is null)
            {
                await route.FulfillAsync(new() { Response = response });
                return;
            }

            edit(json);
            await route.FulfillAsync(new() { Response = response, Body = json.ToJsonString() });
        }
        catch (PlaywrightException)
        {
            // The page went elsewhere before the answer came.
        }
        catch (Exception ex)
        {
            // Nobody waits for a route: without this line the page would only stay empty.
            Console.Error.WriteLine($"  ROUTE {route.Request.Url}: {ex.Message}");
            await route.AbortAsync();
        }
    }
}
