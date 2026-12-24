using K7.Server.Application.Features.Users.Queries.GetUsers;
using K7.Server.Application.Features.Users.Queries.GetUsersPage;
using K7.Server.Domain.Constants;
using K7.Shared.Dtos.Requests;
using K7.Shared.Dtos.Users;
using Microsoft.AspNetCore.Mvc;

namespace K7.Server.Web.Endpoints.Users;

public class GetUsers : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        string groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/users", async (
            [FromServices] ISender sender,
            [FromQuery] string? role,
            [FromQuery] bool? isActive,
            [FromQuery] bool? includeSystem,
            [FromQuery] Guid[]? ids,
            [FromQuery] int? inactiveDays,
            [FromQuery] string? search,
            [FromQuery] UsersOrderingOption? sort,
            [FromQuery] int? pageNumber,
            [FromQuery] int? pageSize,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            if (PagedArray.IsAsked(pageNumber, pageSize))
            {
                var (page, avatarIds) = await sender.Send(new GetUsersPageQuery
                {
                    Ids = ids is { Length: > 0 } ? ids : null,
                    Role = role,
                    IsActive = isActive,
                    InactiveDays = inactiveDays,
                    Search = search,
                    Sort = sort ?? default,
                    IncludeSystemUsers = includeSystem == true,
                    PageNumber = pageNumber ?? 1,
                    PageSize = pageSize ?? PagedArray.DefaultPageSize
                }, cancellationToken);
                return PagedArray.Ok(response, page.WithItems([.. page.Items.Select(user => WithAvatar(user, avatarIds))]));
            }

            var result = await sender.Send(new GetUsersQuery
            {
                Role = role,
                IsActive = isActive,
                IncludeSystemUsers = includeSystem == true
            }, cancellationToken);
            return Results.Ok(result.Users.Select(user => WithAvatar(user, result.AvatarPictureIds)));
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName(type.Name)
        .WithTags(groupName);
    }

    private static UserDto WithAvatar(UserDto user, Dictionary<Guid, Guid> pictureIds) => user with
    {
        AvatarUrl = pictureIds.TryGetValue(user.Id, out var pictureId) ? $"/api/metadata-pictures/{pictureId}" : null
    };
}
