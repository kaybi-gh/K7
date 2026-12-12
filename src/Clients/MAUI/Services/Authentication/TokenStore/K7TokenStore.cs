using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace K7.Clients.MAUI.Services.Authentication.TokenStore;

/// <summary>
/// OpenIddict token store on Microsoft.Data.Sqlite, without EF Core, so the client runs under
/// NativeAOT. Dates are stored as UTC round-trip text, so text comparison orders them.
/// <see cref="UpdateAsync"/> checks the concurrency token: the client redeems a state token
/// through it, and a second redemption of the same state must fail.
/// The two query-based members (<c>IQueryable</c>) are not supported: the OpenIddict client
/// never calls them, and LINQ over a runtime-built queryable needs dynamic code.
/// </summary>
public sealed class K7TokenStore : IOpenIddictTokenStore<K7Token>
{
    private const string Columns = """
        "Id", "ApplicationId", "AuthorizationId", "ConcurrencyToken", "CreationDate", "ExpirationDate",
        "Payload", "Properties", "RedemptionDate", "ReferenceId", "Status", "Subject", "Type"
        """;

    private readonly K7TokenDatabase _database;
    private readonly TimeProvider _timeProvider;

    public K7TokenStore(K7TokenDatabase database, TimeProvider? timeProvider = null)
    {
        _database = database;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public async ValueTask<long> CountAsync(CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM \"Tokens\"";
        var result = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt64(result, CultureInfo.InvariantCulture);
    }

    public ValueTask<long> CountAsync<TResult>(
        Func<IQueryable<K7Token>, IQueryable<TResult>> query,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException("Query-based counts are not supported by the K7 token store.");

    public async ValueTask CreateAsync(K7Token token, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);

        if (string.IsNullOrEmpty(token.Id))
            token.Id = Guid.NewGuid().ToString();

        token.ConcurrencyToken = Guid.NewGuid().ToString();

        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            INSERT INTO "Tokens" ({Columns})
            VALUES ($id, $applicationId, $authorizationId, $concurrencyToken, $creationDate, $expirationDate,
                    $payload, $properties, $redemptionDate, $referenceId, $status, $subject, $type)
            """;
        Bind(command, token, token.ConcurrencyToken);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async ValueTask DeleteAsync(K7Token token, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);

        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM \"Tokens\" WHERE \"Id\" = $id AND \"ConcurrencyToken\" = $concurrencyToken";
        command.Parameters.AddWithValue("$id", token.Id);
        command.Parameters.AddWithValue("$concurrencyToken", token.ConcurrencyToken);

        if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            throw new OpenIddictExceptions.ConcurrencyException("The token was changed or removed by another operation.");
    }

    public IAsyncEnumerable<K7Token> FindAsync(
        string? subject,
        string? client,
        string? status,
        string? type,
        CancellationToken cancellationToken)
    {
        var filters = new List<(string Column, string Value)>();
        if (!string.IsNullOrEmpty(subject)) filters.Add(("Subject", subject));
        if (!string.IsNullOrEmpty(client)) filters.Add(("ApplicationId", client));
        if (!string.IsNullOrEmpty(status)) filters.Add(("Status", status));
        if (!string.IsNullOrEmpty(type)) filters.Add(("Type", type));
        return QueryAsync([.. filters], limit: null, offset: null, cancellationToken);
    }

    public IAsyncEnumerable<K7Token> FindByApplicationIdAsync(string identifier, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);
        return QueryAsync([("ApplicationId", identifier)], limit: null, offset: null, cancellationToken);
    }

    public IAsyncEnumerable<K7Token> FindByAuthorizationIdAsync(string identifier, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);
        return QueryAsync([("AuthorizationId", identifier)], limit: null, offset: null, cancellationToken);
    }

    public ValueTask<K7Token?> FindByIdAsync(string identifier, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);
        return FirstOrDefaultAsync(QueryAsync([("Id", identifier)], limit: 1, offset: null, cancellationToken), cancellationToken);
    }

    public ValueTask<K7Token?> FindByReferenceIdAsync(string identifier, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);
        return FirstOrDefaultAsync(QueryAsync([("ReferenceId", identifier)], limit: 1, offset: null, cancellationToken), cancellationToken);
    }

    public IAsyncEnumerable<K7Token> FindBySubjectAsync(string subject, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        return QueryAsync([("Subject", subject)], limit: null, offset: null, cancellationToken);
    }

    public ValueTask<string?> GetApplicationIdAsync(K7Token token, CancellationToken cancellationToken) =>
        new(token.ApplicationId);

    public ValueTask<TResult?> GetAsync<TState, TResult>(
        Func<IQueryable<K7Token>, TState, IQueryable<TResult>> query,
        TState state,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException("Query-based lookups are not supported by the K7 token store.");

    public ValueTask<string?> GetAuthorizationIdAsync(K7Token token, CancellationToken cancellationToken) =>
        new(token.AuthorizationId);

    public ValueTask<DateTimeOffset?> GetCreationDateAsync(K7Token token, CancellationToken cancellationToken) =>
        new(token.CreationDate);

    public ValueTask<DateTimeOffset?> GetExpirationDateAsync(K7Token token, CancellationToken cancellationToken) =>
        new(token.ExpirationDate);

    public ValueTask<string?> GetIdAsync(K7Token token, CancellationToken cancellationToken) =>
        new(token.Id);

    public ValueTask<string?> GetPayloadAsync(K7Token token, CancellationToken cancellationToken) =>
        new(token.Payload);

    public ValueTask<ImmutableDictionary<string, JsonElement>> GetPropertiesAsync(
        K7Token token,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);

        if (string.IsNullOrEmpty(token.Properties))
            return new(ImmutableDictionary.Create<string, JsonElement>());

        using var document = JsonDocument.Parse(token.Properties);
        var builder = ImmutableDictionary.CreateBuilder<string, JsonElement>();
        foreach (var property in document.RootElement.EnumerateObject())
            builder[property.Name] = property.Value.Clone();

        return new(builder.ToImmutable());
    }

    public ValueTask<DateTimeOffset?> GetRedemptionDateAsync(K7Token token, CancellationToken cancellationToken) =>
        new(token.RedemptionDate);

    public ValueTask<string?> GetReferenceIdAsync(K7Token token, CancellationToken cancellationToken) =>
        new(token.ReferenceId);

    public ValueTask<string?> GetStatusAsync(K7Token token, CancellationToken cancellationToken) =>
        new(token.Status);

    public ValueTask<string?> GetSubjectAsync(K7Token token, CancellationToken cancellationToken) =>
        new(token.Subject);

    public ValueTask<string?> GetTypeAsync(K7Token token, CancellationToken cancellationToken) =>
        new(token.Type);

    public ValueTask<K7Token> InstantiateAsync(CancellationToken cancellationToken) =>
        new(new K7Token());

    public IAsyncEnumerable<K7Token> ListAsync(int? count, int? offset, CancellationToken cancellationToken) =>
        QueryAsync([], count, offset, cancellationToken);

    public IAsyncEnumerable<TResult> ListAsync<TState, TResult>(
        Func<IQueryable<K7Token>, TState, IQueryable<TResult>> query,
        TState state,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException("Query-based listings are not supported by the K7 token store.");

    /// <summary>
    /// Same rule as the EF Core store, without authorizations (the client has none): removes the
    /// tokens created before <paramref name="threshold"/> that are no longer valid or have expired.
    /// </summary>
    public async ValueTask<long> PruneAsync(DateTimeOffset threshold, CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            DELETE FROM "Tokens"
            WHERE "CreationDate" < $threshold
              AND (("Status" IS NULL OR ("Status" <> $inactive AND "Status" <> $valid))
                   OR "ExpirationDate" < $now)
            """;
        command.Parameters.AddWithValue("$threshold", ToDb(threshold));
        command.Parameters.AddWithValue("$now", ToDb(_timeProvider.GetUtcNow()));
        command.Parameters.AddWithValue("$inactive", Statuses.Inactive);
        command.Parameters.AddWithValue("$valid", Statuses.Valid);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public ValueTask<long> RevokeAsync(
        string? subject,
        string? client,
        string? status,
        string? type,
        CancellationToken cancellationToken)
    {
        var filters = new List<(string Column, string Value)>();
        if (!string.IsNullOrEmpty(subject)) filters.Add(("Subject", subject));
        if (!string.IsNullOrEmpty(client)) filters.Add(("ApplicationId", client));
        if (!string.IsNullOrEmpty(status)) filters.Add(("Status", status));
        if (!string.IsNullOrEmpty(type)) filters.Add(("Type", type));
        return RevokeWhereAsync([.. filters], cancellationToken);
    }

    public ValueTask<long> RevokeByApplicationIdAsync(string identifier, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);
        return RevokeWhereAsync([("ApplicationId", identifier)], cancellationToken);
    }

    public ValueTask<long> RevokeByAuthorizationIdAsync(string identifier, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(identifier);
        return RevokeWhereAsync([("AuthorizationId", identifier)], cancellationToken);
    }

    public ValueTask<long> RevokeBySubjectAsync(string subject, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(subject);
        return RevokeWhereAsync([("Subject", subject)], cancellationToken);
    }

    public ValueTask SetApplicationIdAsync(K7Token token, string? identifier, CancellationToken cancellationToken)
    {
        token.ApplicationId = identifier;
        return ValueTask.CompletedTask;
    }

    public ValueTask SetAuthorizationIdAsync(K7Token token, string? identifier, CancellationToken cancellationToken)
    {
        token.AuthorizationId = identifier;
        return ValueTask.CompletedTask;
    }

    public ValueTask SetCreationDateAsync(K7Token token, DateTimeOffset? date, CancellationToken cancellationToken)
    {
        token.CreationDate = date?.ToUniversalTime();
        return ValueTask.CompletedTask;
    }

    public ValueTask SetExpirationDateAsync(K7Token token, DateTimeOffset? date, CancellationToken cancellationToken)
    {
        token.ExpirationDate = date?.ToUniversalTime();
        return ValueTask.CompletedTask;
    }

    public ValueTask SetPayloadAsync(K7Token token, string? payload, CancellationToken cancellationToken)
    {
        token.Payload = payload;
        return ValueTask.CompletedTask;
    }

    public ValueTask SetPropertiesAsync(
        K7Token token,
        ImmutableDictionary<string, JsonElement> properties,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);

        if (properties is not { Count: > 0 })
        {
            token.Properties = null;
            return ValueTask.CompletedTask;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            Indented = false,
        }))
        {
            writer.WriteStartObject();
            foreach (var property in properties)
            {
                writer.WritePropertyName(property.Key);
                property.Value.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        token.Properties = Encoding.UTF8.GetString(stream.ToArray());
        return ValueTask.CompletedTask;
    }

    public ValueTask SetRedemptionDateAsync(K7Token token, DateTimeOffset? date, CancellationToken cancellationToken)
    {
        token.RedemptionDate = date?.ToUniversalTime();
        return ValueTask.CompletedTask;
    }

    public ValueTask SetReferenceIdAsync(K7Token token, string? identifier, CancellationToken cancellationToken)
    {
        token.ReferenceId = identifier;
        return ValueTask.CompletedTask;
    }

    public ValueTask SetStatusAsync(K7Token token, string? status, CancellationToken cancellationToken)
    {
        token.Status = status;
        return ValueTask.CompletedTask;
    }

    public ValueTask SetSubjectAsync(K7Token token, string? subject, CancellationToken cancellationToken)
    {
        token.Subject = subject;
        return ValueTask.CompletedTask;
    }

    public ValueTask SetTypeAsync(K7Token token, string? type, CancellationToken cancellationToken)
    {
        token.Type = type;
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Writes the token only if nobody changed it since it was read: the row must still carry the
    /// concurrency token of this copy. Otherwise <see cref="OpenIddictExceptions.ConcurrencyException"/>,
    /// which the token manager turns into a failed redemption.
    /// </summary>
    public async ValueTask UpdateAsync(K7Token token, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);

        var expected = token.ConcurrencyToken;
        var next = Guid.NewGuid().ToString();

        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE "Tokens" SET
                "ApplicationId" = $applicationId, "AuthorizationId" = $authorizationId,
                "ConcurrencyToken" = $concurrencyToken, "CreationDate" = $creationDate,
                "ExpirationDate" = $expirationDate, "Payload" = $payload, "Properties" = $properties,
                "RedemptionDate" = $redemptionDate, "ReferenceId" = $referenceId, "Status" = $status,
                "Subject" = $subject, "Type" = $type
            WHERE "Id" = $id AND "ConcurrencyToken" = $expected
            """;
        Bind(command, token, next);
        command.Parameters.AddWithValue("$expected", expected);

        if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
            throw new OpenIddictExceptions.ConcurrencyException("The token was changed or removed by another operation.");

        token.ConcurrencyToken = next;
    }

    private async ValueTask<long> RevokeWhereAsync(
        (string Column, string Value)[] filters,
        CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText =
            "UPDATE \"Tokens\" SET \"Status\" = $revoked, \"ConcurrencyToken\" = lower(hex(randomblob(16)))"
            + Where(command, filters);
        command.Parameters.AddWithValue("$revoked", Statuses.Revoked);
        return await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async IAsyncEnumerable<K7Token> QueryAsync(
        (string Column, string Value)[] filters,
        int? limit,
        int? offset,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var connection = await _database.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        var sql = new StringBuilder($"SELECT {Columns} FROM \"Tokens\"");
        sql.Append(Where(command, filters));
        sql.Append(" ORDER BY \"CreationDate\", \"Id\"");
        if (limit is not null || offset is not null)
        {
            sql.Append(" LIMIT $limit OFFSET $offset");
            command.Parameters.AddWithValue("$limit", limit ?? -1);
            command.Parameters.AddWithValue("$offset", offset ?? 0);
        }

        command.CommandText = sql.ToString();

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            yield return Read(reader);
    }

    /// <summary>Column names come from this class only, never from a caller.</summary>
    private static string Where(SqliteCommand command, (string Column, string Value)[] filters)
    {
        if (filters.Length == 0)
            return string.Empty;

        var clauses = new string[filters.Length];
        for (var i = 0; i < filters.Length; i++)
        {
            var name = "$f" + i.ToString(CultureInfo.InvariantCulture);
            clauses[i] = $"\"{filters[i].Column}\" = {name}";
            command.Parameters.AddWithValue(name, filters[i].Value);
        }

        return " WHERE " + string.Join(" AND ", clauses);
    }

    private static async ValueTask<K7Token?> FirstOrDefaultAsync(
        IAsyncEnumerable<K7Token> tokens,
        CancellationToken cancellationToken)
    {
        await foreach (var token in tokens.WithCancellation(cancellationToken))
            return token;
        return null;
    }

    private static void Bind(SqliteCommand command, K7Token token, string concurrencyToken)
    {
        command.Parameters.AddWithValue("$id", token.Id);
        command.Parameters.AddWithValue("$applicationId", (object?)token.ApplicationId ?? DBNull.Value);
        command.Parameters.AddWithValue("$authorizationId", (object?)token.AuthorizationId ?? DBNull.Value);
        command.Parameters.AddWithValue("$concurrencyToken", concurrencyToken);
        command.Parameters.AddWithValue("$creationDate", ToDb(token.CreationDate));
        command.Parameters.AddWithValue("$expirationDate", ToDb(token.ExpirationDate));
        command.Parameters.AddWithValue("$payload", (object?)token.Payload ?? DBNull.Value);
        command.Parameters.AddWithValue("$properties", (object?)token.Properties ?? DBNull.Value);
        command.Parameters.AddWithValue("$redemptionDate", ToDb(token.RedemptionDate));
        command.Parameters.AddWithValue("$referenceId", (object?)token.ReferenceId ?? DBNull.Value);
        command.Parameters.AddWithValue("$status", (object?)token.Status ?? DBNull.Value);
        command.Parameters.AddWithValue("$subject", (object?)token.Subject ?? DBNull.Value);
        command.Parameters.AddWithValue("$type", (object?)token.Type ?? DBNull.Value);
    }

    private static K7Token Read(SqliteDataReader reader) => new()
    {
        Id = reader.GetString(0),
        ApplicationId = GetString(reader, 1),
        AuthorizationId = GetString(reader, 2),
        ConcurrencyToken = reader.GetString(3),
        CreationDate = GetDate(reader, 4),
        ExpirationDate = GetDate(reader, 5),
        Payload = GetString(reader, 6),
        Properties = GetString(reader, 7),
        RedemptionDate = GetDate(reader, 8),
        ReferenceId = GetString(reader, 9),
        Status = GetString(reader, 10),
        Subject = GetString(reader, 11),
        Type = GetString(reader, 12),
    };

    private static object ToDb(DateTimeOffset? date) =>
        date is { } value
            ? value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)
            : DBNull.Value;

    private static string? GetString(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal) ? null : reader.GetString(ordinal);

    private static DateTimeOffset? GetDate(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal)
            ? null
            : DateTimeOffset.Parse(reader.GetString(ordinal), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
