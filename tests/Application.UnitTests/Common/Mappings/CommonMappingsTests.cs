using K7.Server.Application.Common.Mappings;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Entities.Collections;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Entities.Playlists;
using K7.Server.Domain.Entities.Restrictions;
using K7.Server.Domain.Entities.Users;
using K7.Server.Domain.Enums;

namespace K7.Server.Application.UnitTests.Common.Mappings;

public class CommonMappingsTests
{
    [Test]
    public void ToPlaylistDto_ShouldMapCoreFields()
    {
        var playlist = new Playlist
        {
            Id = Guid.NewGuid(),
            Title = "Favs",
            Description = "Desc",
            MediaType = MediaType.Movie,
            UserId = Guid.NewGuid(),
            VisibilityScope = VisibilityScope.LocalServer
        };
        playlist.Items.Add(new PlaylistItem { MediaId = Guid.NewGuid(), Order = 0 });

        var dto = playlist.ToPlaylistDto();

        dto.Id.Should().Be(playlist.Id);
        dto.Title.Should().Be("Favs");
        dto.Description.Should().Be("Desc");
        dto.MediaType.Should().Be(MediaType.Movie);
        dto.ItemCount.Should().Be(1);
        dto.IsDynamicPlaylist.Should().BeFalse();
        dto.VisibilityScope.Should().Be(VisibilityScope.LocalServer);
    }

    [Test]
    public void ToCollectionDto_ShouldMapVisibilityScope()
    {
        var collection = new Collection
        {
            Id = Guid.NewGuid(),
            Title = "Favs",
            UserId = Guid.NewGuid(),
            VisibilityScope = VisibilityScope.Federation,
            IsPublic = true
        };

        var dto = collection.ToCollectionDto();

        dto.VisibilityScope.Should().Be(VisibilityScope.Federation);
        dto.IsPublic.Should().BeTrue();
    }

    [Test]
    public void ToLiteCollectionDto_ShouldPreviewTheTitlesTheServerDoesNotHave_InTheirOrder()
    {
        var movie = new Movie { Id = Guid.NewGuid(), Title = "Dune" };
        var poster = new MetadataPicture { Id = Guid.NewGuid(), Type = MetadataPictureType.Poster, LocalPath = "poster.jpg" };
        movie.Pictures.Add(poster);
        var collection = new Collection { Id = Guid.NewGuid(), Title = "Wishes", Kind = CollectionKind.Wishes };
        collection.Items.Add(new CollectionItem { Order = 2, Media = movie });
        collection.Items.Add(new CollectionItem { Order = 1, ExternalId = "603", ExternalPosterUrl = "https://image.example/603.jpg" });
        collection.Items.Add(new CollectionItem { Order = 0, ExternalId = "604" });

        var urls = collection.ToLiteCollectionDto().PreviewImageUrls;

        urls.Should().HaveCount(2, "an entry without a picture is left out");
        urls[0].Should().Be("https://image.example/603.jpg");
        urls[1].Should().Contain(poster.Id.ToString());
    }

    [Test]
    public void ToLibraryDto_ShouldMapScanAndProviderSettings()
    {
        var library = new Library
        {
            Id = Guid.NewGuid(),
            Title = "Movies",
            MediaType = LibraryMediaType.Movie,
            LibraryGroupId = Guid.NewGuid(),
            RootPath = @"C:\media",
            MetadataProviderName = "tmdb",
            MetadataLanguage = "fr",
            MetadataFallbackLanguage = "en",
            RealtimeMonitorEnabled = false,
            AutoScanIntervalHours = 0
        };

        var dto = library.ToLibraryDto();

        dto.Title.Should().Be("Movies");
        dto.RootPath.Should().Be(@"C:\media");
        dto.MetadataProviderName.Should().Be("tmdb");
        dto.RealtimeMonitorEnabled.Should().BeFalse();
        dto.AutoScanIntervalHours.Should().Be(0);
    }

    [Test]
    public void ToUserDto_ShouldHidePinHashByDefault()
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            DisplayName = "Ada",
            PinHash = "secret-hash",
            Role = "User"
        };

        var dto = user.ToUserDto();

        dto.DisplayName.Should().Be("Ada");
        dto.HasPin.Should().BeTrue();
        dto.PinHash.Should().BeNull();
        dto.IsGuest.Should().BeFalse();
    }

    [Test]
    public void ToContentRestrictionProfileDto_ShouldIncludeUserCount()
    {
        var profile = new ContentRestrictionProfile
        {
            Id = Guid.NewGuid(),
            Name = "Kids",
            Description = "Safe"
        };
        profile.Users.Add(new User { DisplayName = "a" });
        profile.Users.Add(new User { DisplayName = "b" });

        var dto = profile.ToContentRestrictionProfileDto();

        dto.Name.Should().Be("Kids");
        dto.Description.Should().Be("Safe");
        dto.UserCount.Should().Be(2);
    }
}
