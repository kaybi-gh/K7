using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Playlists;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Settings;
using K7.Server.Infrastructure.Database.Context.Identity;
using K7.Server.Web.Services;
using K7.Shared.Dtos.Requests;
using K7.Shared.Services;
using K7.Tests.Helpers.Smoke;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace K7.Server.Web.SmokeTests;

/// <summary>What the edit dialog of a playlist sends, through the client and the whole host.</summary>
[TestFixture]
public class PlaylistEditTests
{
    private SmokeWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _app = null!;
    private K7ServerService _client = null!;
    private readonly Guid _playlistId = Guid.NewGuid();
    private readonly List<Guid> _itemIds = [];

    [OneTimeSetUp]
    public async Task OneTimeSetUp()
    {
        _factory = new SmokeWebApplicationFactory();
        _app = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IUser>();
            services.AddScoped<IUser, CurrentUser>();
        }));

        using var scope = _app.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await scope.ServiceProvider.GetRequiredService<IServerSettingsService>().SetAsync(ServerSettingKeys.SetupCompleted, true);

        var identity = new ApplicationUser { UserName = $"listener-{Guid.NewGuid():N}" };
        (await userManager.CreateAsync(identity)).Succeeded.Should().BeTrue();
        (await userManager.AddToRoleAsync(identity, Roles.User)).Succeeded.Should().BeTrue();
        var user = new User { Id = Guid.NewGuid(), IdentityUserId = identity.Id, DisplayName = "listener" };
        context.Users.Add(user);

        var (fullKey, keyHash, keyPrefix) = scope.ServiceProvider.GetRequiredService<IApiKeyService>().GenerateKey();
        context.ApiKeys.Add(new ApiKey
        {
            Id = Guid.NewGuid(),
            Name = "listener",
            KeyHash = keyHash,
            KeyPrefix = keyPrefix,
            Scope = ApiKeyScope.Write,
            CreatedByUserId = user.Id
        });

        context.Playlists.Add(new Playlist { Id = _playlistId, UserId = user.Id, Title = "Before", MediaType = MediaType.Movie });
        for (var order = 0; order < 3; order++)
        {
            var movie = new Movie { Id = Guid.NewGuid(), Title = $"Movie {order}" };
            var item = new PlaylistItem { Id = Guid.NewGuid(), PlaylistId = _playlistId, MediaId = movie.Id, Order = order };
            context.Medias.Add(movie);
            context.PlaylistItems.Add(item);
            _itemIds.Add(item.Id);
        }

        await context.SaveChangesAsync(CancellationToken.None);

        var http = _app.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost/")
        });
        http.DefaultRequestHeaders.Add(ApiKeyAuthenticationDefaults.HeaderName, fullKey);
        _client = new K7ServerService(http);
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _app.Dispose();
        _factory.Dispose();
    }

    [Test]
    public async Task UpdatePlaylist_ShouldRenameThePlaylist_WhenSentByTheClient()
    {
        await _client.UpdatePlaylistAsync(_playlistId, new UpdatePlaylistRequest { Title = "After", MediaType = MediaType.Movie });

        (await _client.GetPlaylistAsync(_playlistId))!.Title.Should().Be("After");
    }

    [Test]
    public async Task SetPlaylistOrder_ShouldOrderTheItems_WhenSentByTheClient()
    {
        List<Guid> asked = [_itemIds[2], _itemIds[0], _itemIds[1]];

        await _client.SetPlaylistOrderAsync(_playlistId, asked);

        var page = await _client.GetPlaylistItemsAsync(_playlistId, includeUnavailable: true);
        page!.Items!.Select(i => i.Id).Should().Equal(asked);
    }
}
