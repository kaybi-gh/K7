using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using K7.Demo.Capture;
using K7.Shared.Services;

namespace K7.Demo.Local;

/// <summary>The API of the local server, signed in as one account.</summary>
internal sealed partial class DemoClient : IDisposable
{
    private readonly HttpClient _httpClient;

    private DemoClient(HttpClient httpClient)
    {
        _httpClient = httpClient;
        Api = new K7ServerService(httpClient);
    }

    public K7ServerService Api { get; }

    /// <summary>A client that accepts the development certificate. Only for this computer.</summary>
    public static HttpClient CreateHttpClient(Uri baseUrl)
    {
        if (!baseUrl.IsLoopback)
            throw new DemoException($"{baseUrl} is not a local server.");

        return new HttpClient(new HttpClientHandler
        {
            CookieContainer = new CookieContainer(),
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
        })
        {
            BaseAddress = baseUrl
        };
    }

    public static async Task<DemoClient> SignInAsync(
        Uri baseUrl, DemoAccount account, CancellationToken cancellationToken = default)
    {
        var client = CreateHttpClient(baseUrl);
        var page = await client.GetStringAsync("sign-in", cancellationToken);
        var fields = HiddenInput().Matches(page)
            .Select(match => (Name: Attribute(match.Value, "name"), Value: Attribute(match.Value, "value")))
            .Where(field => field.Name.Length > 0)
            .DistinctBy(field => field.Name)
            .ToDictionary(field => field.Name, field => field.Value);
        fields["Input.Username"] = account.Username;
        fields["Input.Password"] = account.Password;

        using var response = await client.PostAsync("sign-in", new FormUrlEncodedContent(fields), cancellationToken);
        using var me = await client.GetAsync("api/users/me", cancellationToken);
        if (!me.IsSuccessStatusCode)
        {
            client.Dispose();
            throw new DemoException(
                $"{account.Username} could not sign in (form {(int)response.StatusCode}, account {(int)me.StatusCode}).");
        }

        return new DemoClient(client);
    }

    /// <summary>For the import routes, which the shared client does not have.</summary>
    public async Task PostAsync<T>(string path, T body, CancellationToken cancellationToken = default)
    {
        using var response = await _httpClient.PostAsJsonAsync(path, body, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var details = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new DemoException($"{path} answered {(int)response.StatusCode}: {details}");
        }
    }

    public void Dispose() => _httpClient.Dispose();

    private static string Attribute(string tag, string name)
    {
        var match = Regex.Match(tag, $"\\s{name}=\"([^\"]*)\"");
        return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value) : "";
    }

    [GeneratedRegex("<input[^>]*type=\"hidden\"[^>]*>")]
    private static partial Regex HiddenInput();
}
