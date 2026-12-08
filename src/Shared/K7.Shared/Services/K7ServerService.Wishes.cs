using System.Net.Http.Json;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Entities.Collections;
using K7.Shared.Extensions;

namespace K7.Shared.Services;

/// <summary>Wish collections: titles outside the catalog in a collection, and the default one of the account.</summary>
public partial class K7ServerService
{
    private const string WishesPath = "api/users/me/wishes";

    public async Task<Guid> AddCollectionTitleAsync(Guid collectionId, MediaType mediaType, string externalId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsJsonAsync(
            $"api/collections/{collectionId}/titles",
            new { MediaType = mediaType, ExternalId = externalId },
            _serializerOptions,
            cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
        return await response.Content.ReadFromJsonAsync<Guid>(_serializerOptions, cancellationToken);
    }

    public async Task SetDefaultWishCollectionAsync(Guid collectionId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PostAsync($"api/collections/{collectionId}/default", content: null, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task SetCollectionHiddenAsync(Guid collectionId, bool hidden, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsJsonAsync(
            $"api/collections/{collectionId}/hidden", new { Hidden = hidden }, _serializerOptions, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task<WishesDto?> GetWishesAsync(CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromJsonAsync<WishesDto>(WishesPath, _serializerOptions, cancellationToken);

    public async Task AddWishAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsync(TitlePath(WishesPath, mediaType, externalId), content: null, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task RemoveWishAsync(MediaType mediaType, string externalId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync(TitlePath(WishesPath, mediaType, externalId), cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task<bool> IsMediaWishedAsync(Guid mediaId, CancellationToken cancellationToken = default) =>
        await HttpClient.GetFromJsonAsync<bool>($"{WishesPath}/medias/{mediaId}", _serializerOptions, cancellationToken);

    public async Task AddMediaWishAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.PutAsync($"{WishesPath}/medias/{mediaId}", content: null, cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }

    public async Task RemoveMediaWishAsync(Guid mediaId, CancellationToken cancellationToken = default)
    {
        var response = await HttpClient.DeleteAsync($"{WishesPath}/medias/{mediaId}", cancellationToken);
        await response.EnsureSuccessWithDetailsAsync(cancellationToken);
    }
}
