using System.Globalization;
using K7.Server.Application.Common.Models;
using K7.Shared;

namespace K7.Server.Web.Endpoints;

/// <summary>
/// Pages of a route that answers with an array. Its body stays an array, so that apps older than the
/// paging still read it: the number of results goes in a header.
/// </summary>
public static class PagedArray
{
    /// <summary>Size of a page when only its number is given.</summary>
    public const int DefaultPageSize = 50;

    /// <summary>The client asks for a page. Without one it gets the whole list, as it always did.</summary>
    public static bool IsAsked(int? pageNumber, int? pageSize) => pageNumber is not null || pageSize is not null;

    public static IResult Ok<T>(HttpResponse response, PaginatedList<T> page)
    {
        response.Headers[PagingHeaders.TotalCount] = page.TotalCount.ToString(CultureInfo.InvariantCulture);
        return Results.Ok(page.Items);
    }
}
