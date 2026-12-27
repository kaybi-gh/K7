using K7.Server.Application.Features.Collections.Commands.AddCollectionTitle;
using K7.Server.Application.Features.Collections.Commands.AddMediaWish;
using K7.Server.Application.Features.Collections.Commands.AddWish;
using K7.Server.Application.Features.Collections.Commands.RemoveMediaWish;
using K7.Server.Application.Features.Collections.Commands.RemoveWish;
using K7.Server.Application.Features.Collections.Commands.SetCollectionHidden;
using K7.Server.Application.Features.Collections.Commands.SetDefaultWishCollection;
using K7.Server.Application.Features.Collections.Queries.GetMediaWishLists;
using K7.Server.Application.Features.Collections.Queries.GetMediaWishState;
using K7.Server.Application.Features.Collections.Queries.GetWishes;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Enums;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Collections;

public class GetWishesEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/users/me/wishes", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetWishesQuery(), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class AddWishEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPut("/api/users/me/wishes/{mediaType}/{externalId}", async (
            MediaType mediaType,
            string externalId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new AddWishCommand(mediaType, externalId), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class RemoveWishEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapDelete("/api/users/me/wishes/{mediaType}/{externalId}", async (
            MediaType mediaType,
            string externalId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new RemoveWishCommand(mediaType, externalId), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetMediaWishStateEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/users/me/wishes/medias/{mediaId:guid}", async (
            Guid mediaId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetMediaWishStateQuery(mediaId), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class GetMediaWishListsEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/users/me/wishes/medias/{mediaId:guid}/lists", async (
            Guid mediaId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new GetMediaWishListsQuery(mediaId), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class AddMediaWishEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPut("/api/users/me/wishes/medias/{mediaId:guid}", async (
            Guid mediaId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            Results.Ok(await sender.Send(new AddMediaWishCommand(mediaId), cancellationToken)))
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class RemoveMediaWishEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapDelete("/api/users/me/wishes/medias/{mediaId:guid}", async (
            Guid mediaId,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new RemoveMediaWishCommand(mediaId), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class AddCollectionTitleEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/api/collections/{collectionId:guid}/titles", async (
            Guid collectionId,
            [FromBody] AddCollectionTitleRequest request,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            var itemId = await sender.Send(
                new AddCollectionTitleCommand(collectionId, request.MediaType, request.ExternalId), cancellationToken);
            return Results.Created($"/api/collections/{collectionId}", itemId);
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class SetDefaultWishCollectionEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPost("/api/collections/{id:guid}/default", async (
            Guid id,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new SetDefaultWishCollectionCommand(id), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public class SetCollectionHiddenEndpoint : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapPut("/api/collections/{id:guid}/hidden", async (
            Guid id,
            [FromBody] SetCollectionHiddenRequest request,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new SetCollectionHiddenCommand(id, request.Hidden), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.UserOrAbove)
        .WithName(type.Name)
        .WithTags(groupName);
    }
}

public record AddCollectionTitleRequest(MediaType MediaType, string ExternalId);

public record SetCollectionHiddenRequest(bool Hidden);
