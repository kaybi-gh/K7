using K7.Server.Application.Features.Discovery.Commands.DeleteDefaultDiscoveryPreferences;
using K7.Server.Application.Features.Discovery.Commands.DeleteDiscoveryPreferences;
using K7.Server.Application.Features.Discovery.Commands.DeleteDiscoveryVisibility;
using K7.Server.Application.Features.Discovery.Commands.UpdateDefaultDiscoveryPreferences;
using K7.Server.Application.Features.Discovery.Commands.UpdateDiscoveryCard;
using K7.Server.Application.Features.Discovery.Commands.UpdateDiscoveryPreferences;
using K7.Server.Application.Features.Discovery.Commands.UpdateDiscoveryVisibility;
using K7.Server.Application.Features.Discovery.Commands.UpdateDiscoverySettings;
using K7.Server.Application.Features.Discovery.Commands.UploadDiscoveryCardPicture;
using K7.Server.Application.Features.Discovery.Queries.BrowseExternalTitles;
using K7.Server.Application.Features.Discovery.Queries.GetDefaultDiscoveryPreferences;
using K7.Server.Application.Features.Discovery.Queries.GetDiscoveryAvailability;
using K7.Server.Application.Features.Discovery.Queries.GetDiscoveryCard;
using K7.Server.Application.Features.Discovery.Queries.GetDiscoveryPreferences;
using K7.Server.Application.Features.Discovery.Queries.GetDiscoveryRows;
using K7.Server.Application.Features.Discovery.Queries.GetDiscoverySettings;
using K7.Server.Application.Features.Discovery.Queries.GetExternalAlbumPreviews;
using K7.Server.Application.Features.Discovery.Queries.GetExternalGenres;
using K7.Server.Application.Features.Discovery.Queries.GetExternalPerson;
using K7.Server.Application.Features.Discovery.Queries.GetExternalTitle;
using K7.Server.Application.Features.Discovery.Queries.GetMusicDiscoveryRows;
using K7.Server.Application.Features.Discovery.Queries.GetSerieLinkedMovies;
using K7.Server.Application.Features.Discovery.Queries.SearchExternalTitles;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Discovery;

public class GetDiscoveryAvailabilityEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/discovery/availability", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetDiscoveryAvailabilityQuery(), cancellationToken)))
        .RequireAuthorization(Policies.GuestOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetDiscoveryCardEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/discovery/card", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetDiscoveryCardQuery(), cancellationToken)))
        .Produces<DiscoveryCardDto>()
        .RequireAuthorization(Policies.GuestOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class UpdateDiscoveryCardEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPut("/api/discovery/card", async (
            [FromBody] UpdateDiscoveryCardRequest request,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new UpdateDiscoveryCardCommand(request.PictureId, request.Color, request.Description), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class UploadDiscoveryCardPictureEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/api/discovery/card/picture", async (
            IFormFile file,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await using var stream = file.OpenReadStream();
            return Results.Ok(await sender.Send(new UploadDiscoveryCardPictureCommand(stream, file.FileName), cancellationToken));
        })
        .Produces<Guid>()
        .RequireAuthorization(Policies.AdminOnly)
        .DisableAntiforgery()
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetExternalTitleEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/discovery/titles/{mediaType}/{externalId}", async (
            MediaType mediaType,
            string externalId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetExternalTitleQuery(mediaType, externalId), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetSerieLinkedMoviesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/discovery/series/{serieId:guid}/linked-movies", async (
            Guid serieId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetSerieLinkedMoviesQuery(serieId), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetExternalAlbumPreviewsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/discovery/albums/{externalId}/previews", async (
            string externalId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetExternalAlbumPreviewsQuery(externalId), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetExternalPersonEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/discovery/persons/{externalId}", async (
            string externalId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetExternalPersonQuery(externalId), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class SearchExternalTitlesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/discovery/search", async (
            [FromQuery] string? q,
            [FromQuery] bool? music,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new SearchExternalTitlesQuery(q ?? string.Empty, music ?? false), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class BrowseExternalTitlesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/discovery/browse/{mediaType}", async (
            MediaType mediaType,
            [FromQuery] string? genre,
            [FromQuery] ExternalBrowsePeriod? period,
            [FromQuery] int? year,
            [FromQuery] string? kind,
            [FromQuery] int? decade,
            [FromQuery] ExternalBrowseSort? sort,
            [FromQuery] bool? descending,
            [FromQuery] int? page,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(
                new BrowseExternalTitlesQuery(new ExternalBrowseRequest
                {
                    MediaType = mediaType,
                    GenreId = genre,
                    Period = period ?? ExternalBrowsePeriod.Any,
                    Year = year,
                    ReleaseKind = kind,
                    Decade = decade,
                    Sort = sort ?? ExternalBrowseSort.Popularity,
                    Descending = descending ?? true,
                    Page = page ?? 1
                }),
                cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetExternalGenresEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/discovery/genres/{mediaType}", async (
            MediaType mediaType,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetExternalGenresQuery(mediaType), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetDiscoveryRowsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/discovery/rows", async (
            [FromQuery] MediaType mediaType,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetDiscoveryRowsQuery(mediaType), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetMusicDiscoveryRowsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/discovery/music-rows", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetMusicDiscoveryRowsQuery(), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetDiscoverySettingsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/admin/discovery", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetDiscoverySettingsQuery(), cancellationToken)))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class UpdateDiscoverySettingsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPut("/api/admin/discovery", async (
            [FromBody] DiscoverySettingsDto settings,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new UpdateDiscoverySettingsCommand(settings), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetDiscoveryPreferencesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/discovery/preferences", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetDiscoveryPreferencesQuery(), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class UpdateDiscoveryPreferencesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPut("/api/discovery/preferences", async (
            [FromBody] DiscoveryPreferencesDto preferences,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new UpdateDiscoveryPreferencesCommand { Preferences = preferences }, cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class DeleteDiscoveryPreferencesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapDelete("/api/discovery/preferences", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new DeleteDiscoveryPreferencesCommand(), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class UpdateDiscoveryVisibilityEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPut("/api/discovery/visibility", async (
            [FromBody] DiscoveryVisibilityDto visibility,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new UpdateDiscoveryVisibilityCommand { Visibility = visibility }, cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class DeleteDiscoveryVisibilityEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapDelete("/api/discovery/visibility", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new DeleteDiscoveryVisibilityCommand(), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetDefaultDiscoveryPreferencesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/admin/discovery/preferences", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetDefaultDiscoveryPreferencesQuery(), cancellationToken)))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class UpdateDefaultDiscoveryPreferencesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPut("/api/admin/discovery/preferences", async (
            [FromBody] DiscoveryPreferencesDto preferences,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new UpdateDefaultDiscoveryPreferencesCommand { Preferences = preferences }, cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class DeleteDefaultDiscoveryPreferencesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapDelete("/api/admin/discovery/preferences", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new DeleteDefaultDiscoveryPreferencesCommand(), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}
