using K7.Clients.MAUI.Services.Authentication.TokenStore;
using Microsoft.Data.Sqlite;
using OpenIddict.Abstractions;

namespace K7.Clients.MAUI.SmokeTests;

[TestFixture]
public class K7TokenStoreTests
{
    private string _directory = "";
    private K7TokenStore _store = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), "k7-token-store-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _store = new K7TokenStore(new K7TokenDatabase(_directory));
    }

    [TearDown]
    public void TearDown()
    {
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Test]
    public async Task CreateAsync_ShouldStoreToken_WhenReadBackById()
    {
        var token = await NewTokenAsync("ref-1");

        var found = await _store.FindByIdAsync(token.Id!, CancellationToken.None);

        found.Should().NotBeNull();
        found!.ReferenceId.Should().Be("ref-1");
        found.Subject.Should().Be("user-1");
        found.Status.Should().Be(OpenIddictConstants.Statuses.Valid);
        found.ExpirationDate.Should().Be(token.ExpirationDate);
        (await _store.GetPropertiesAsync(found, CancellationToken.None))["k"].GetString().Should().Be("v");
    }

    [Test]
    public async Task FindByReferenceIdAsync_ShouldReturnNull_WhenUnknown()
    {
        await NewTokenAsync("ref-1");

        var found = await _store.FindByReferenceIdAsync("other", CancellationToken.None);

        found.Should().BeNull();
    }

    [Test]
    public async Task UpdateAsync_ShouldThrowConcurrencyException_WhenAnotherCopyWasSavedFirst()
    {
        var token = await NewTokenAsync("ref-1");
        var first = (await _store.FindByIdAsync(token.Id!, CancellationToken.None))!;
        var second = (await _store.FindByIdAsync(token.Id!, CancellationToken.None))!;

        first.Status = OpenIddictConstants.Statuses.Redeemed;
        await _store.UpdateAsync(first, CancellationToken.None);

        second.Status = OpenIddictConstants.Statuses.Redeemed;
        var act = async () => await _store.UpdateAsync(second, CancellationToken.None);

        await act.Should().ThrowAsync<OpenIddictExceptions.ConcurrencyException>();
    }

    [Test]
    public async Task RevokeBySubjectAsync_ShouldRevokeOnlyThatSubject_WhenSeveralSubjectsExist()
    {
        var mine = await NewTokenAsync("ref-1");
        var other = await NewTokenAsync("ref-2", subject: "user-2");

        var revoked = await _store.RevokeBySubjectAsync("user-1", CancellationToken.None);

        revoked.Should().Be(1);
        (await _store.FindByIdAsync(mine.Id!, CancellationToken.None))!.Status.Should().Be(OpenIddictConstants.Statuses.Revoked);
        (await _store.FindByIdAsync(other.Id!, CancellationToken.None))!.Status.Should().Be(OpenIddictConstants.Statuses.Valid);
    }

    [Test]
    public async Task PruneAsync_ShouldRemoveExpiredTokens_WhenOlderThanThreshold()
    {
        var expired = await NewTokenAsync("ref-1", expiresIn: TimeSpan.FromHours(-1), createdAgo: TimeSpan.FromDays(2));
        var valid = await NewTokenAsync("ref-2");

        var pruned = await _store.PruneAsync(DateTimeOffset.UtcNow.AddDays(-1), CancellationToken.None);

        pruned.Should().Be(1);
        (await _store.FindByIdAsync(expired.Id!, CancellationToken.None)).Should().BeNull();
        (await _store.FindByIdAsync(valid.Id!, CancellationToken.None)).Should().NotBeNull();
    }

    private async Task<K7Token> NewTokenAsync(
        string referenceId,
        string subject = "user-1",
        TimeSpan? expiresIn = null,
        TimeSpan? createdAgo = null)
    {
        var now = DateTimeOffset.UtcNow;
        var token = await _store.InstantiateAsync(CancellationToken.None);
        await _store.SetReferenceIdAsync(token, referenceId, CancellationToken.None);
        await _store.SetSubjectAsync(token, subject, CancellationToken.None);
        await _store.SetStatusAsync(token, OpenIddictConstants.Statuses.Valid, CancellationToken.None);
        await _store.SetTypeAsync(token, OpenIddictConstants.TokenTypeIdentifiers.RefreshToken, CancellationToken.None);
        await _store.SetCreationDateAsync(token, now - (createdAgo ?? TimeSpan.Zero), CancellationToken.None);
        await _store.SetExpirationDateAsync(token, now + (expiresIn ?? TimeSpan.FromHours(1)), CancellationToken.None);
        await _store.SetPropertiesAsync(
            token,
            System.Collections.Immutable.ImmutableDictionary<string, System.Text.Json.JsonElement>.Empty
                .Add("k", System.Text.Json.JsonDocument.Parse("\"v\"").RootElement),
            CancellationToken.None);
        await _store.CreateAsync(token, CancellationToken.None);
        return token;
    }
}
