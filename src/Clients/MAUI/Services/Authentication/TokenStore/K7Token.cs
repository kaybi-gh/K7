namespace K7.Clients.MAUI.Services.Authentication.TokenStore;

/// <summary>
/// A token entry of the OpenIddict client (state tokens of a browser login, and the tokens
/// returned by the server), kept in SQLite by <see cref="K7TokenStore"/>.
/// </summary>
public sealed class K7Token
{
    public string Id { get; set; } = string.Empty;
    public string? ApplicationId { get; set; }
    public string? AuthorizationId { get; set; }

    /// <summary>Replaced on every update. An update made from a stale copy fails.</summary>
    public string ConcurrencyToken { get; set; } = Guid.NewGuid().ToString();

    public DateTimeOffset? CreationDate { get; set; }
    public DateTimeOffset? ExpirationDate { get; set; }
    public string? Payload { get; set; }

    /// <summary>JSON object of the extra properties, or <see langword="null"/>.</summary>
    public string? Properties { get; set; }

    public DateTimeOffset? RedemptionDate { get; set; }
    public string? ReferenceId { get; set; }
    public string? Status { get; set; }
    public string? Subject { get; set; }
    public string? Type { get; set; }
}
