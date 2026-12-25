using System.Net.Mime;
using K7.Server.Application.Features.DiagnosticReports;
using K7.Server.Application.Features.DiagnosticReports.Commands.DeleteClientDiagnosticReport;
using K7.Server.Application.Features.DiagnosticReports.Commands.SubmitClientDiagnosticReport;
using K7.Server.Application.Features.DiagnosticReports.Queries.DownloadClientDiagnosticReport;
using K7.Server.Application.Features.DiagnosticReports.Queries.DownloadServerDiagnosticReport;
using K7.Server.Application.Features.DiagnosticReports.Queries.GetClientDiagnosticReportFilters;
using K7.Server.Application.Features.DiagnosticReports.Queries.GetClientDiagnosticReportsPage;
using K7.Server.Application.Features.DiagnosticReports.Queries.GetDiagnosticRedactionKey;
using K7.Server.Application.Features.DiagnosticReports.Queries.ListClientDiagnosticReports;
using K7.Server.Domain.Constants;
using K7.Server.Web.Infrastructure;
using K7.Shared.Dtos.Diagnostics;
using K7.Shared.Dtos.Requests;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace K7.Server.Web.Endpoints.Diagnostics;

public class ClientDiagnosticReports : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpointRouteBuilder)
    {
        var type = GetType();
        var groupName = type.Namespace!.Split('.').Last();

        endpointRouteBuilder.MapGet("/api/diagnostics/redaction-key", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            var key = await sender.Send(new GetDiagnosticRedactionKeyQuery(), cancellationToken);
            return Results.Ok(new { key });
        })
        .RequireAuthorization(Policies.GuestOrAbove)
        .WithName("GetDiagnosticRedactionKey")
        .WithTags(groupName);

        endpointRouteBuilder.MapPost("/api/diagnostics/client-reports", async (
            [FromBody] ClientDiagnosticReportPayload payload,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            var file = await sender.Send(new SubmitClientDiagnosticReportCommand(payload), cancellationToken);
            return Results.File(file.Bytes, MediaTypeNames.Application.Zip, file.FileName);
        })
        .RequireAuthorization(Policies.GuestOrAbove)
        .RequireRateLimiting(RateLimitingExtensions.DiagnosticReportPolicy)
        .AddEndpointFilter(LimitBody)
        .WithName(type.Name)
        .WithTags(groupName);

        // The same report, kept by the server: the caller only needs its id, to link it to
        // something else (a problem reported on a media).
        endpointRouteBuilder.MapPost("/api/diagnostics/client-reports/receipt", async (
            [FromBody] ClientDiagnosticReportPayload payload,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            payload.Store = true;
            var file = await sender.Send(new SubmitClientDiagnosticReportCommand(payload), cancellationToken);
            return Results.Ok(new ClientDiagnosticReportReceiptDto { Id = file.ReportId ?? Guid.Empty });
        })
        .RequireAuthorization(Policies.GuestOrAbove)
        .RequireRateLimiting(RateLimitingExtensions.DiagnosticReportPolicy)
        .AddEndpointFilter(LimitBody)
        .WithName("StoreClientDiagnosticReport")
        .WithTags(groupName);

        endpointRouteBuilder.MapGet("/api/diagnostics/client-reports", async (
            [FromServices] ISender sender,
            [FromQuery] Guid? userId,
            [FromQuery] Guid? deviceId,
            [FromQuery] string? platform,
            [FromQuery] string? search,
            [FromQuery] ClientDiagnosticReportsOrderingOption? sort,
            [FromQuery] int? pageNumber,
            [FromQuery] int? pageSize,
            HttpResponse response,
            CancellationToken cancellationToken) =>
        {
            if (PagedArray.IsAsked(pageNumber, pageSize))
            {
                return PagedArray.Ok(response, await sender.Send(
                    new GetClientDiagnosticReportsPageQuery
                    {
                        UserId = userId,
                        DeviceId = deviceId,
                        Platform = platform,
                        Search = search,
                        Sort = sort ?? default,
                        PageNumber = pageNumber ?? 1,
                        PageSize = pageSize ?? PagedArray.DefaultPageSize
                    },
                    cancellationToken));
            }

            return Results.Ok(await sender.Send(new ListClientDiagnosticReportsQuery(), cancellationToken));
        })
        .Produces<IReadOnlyList<ClientDiagnosticReportListItemDto>>()
        .RequireAuthorization(Policies.AdminOnly)
        .WithName("ListClientDiagnosticReports")
        .WithTags(groupName);

        endpointRouteBuilder.MapGet("/api/diagnostics/client-reports/filters", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
            await sender.Send(new GetClientDiagnosticReportFiltersQuery(), cancellationToken))
        .RequireAuthorization(Policies.AdminOnly)
        .WithName("GetClientDiagnosticReportFilters")
        .WithTags(groupName);

        endpointRouteBuilder.MapGet("/api/diagnostics/client-reports/{id:guid}", async (
            Guid id,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            var file = await sender.Send(new DownloadClientDiagnosticReportQuery(id), cancellationToken);
            return Results.File(file.Bytes, MediaTypeNames.Application.Zip, file.FileName);
        })
        .RequireAuthorization(Policies.GuestOrAbove)
        .WithName("DownloadClientDiagnosticReport")
        .WithTags(groupName);

        endpointRouteBuilder.MapDelete("/api/diagnostics/client-reports/{id:guid}", async (
            Guid id,
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            await sender.Send(new DeleteClientDiagnosticReportCommand(id), cancellationToken);
            return Results.NoContent();
        })
        .RequireAuthorization(Policies.GuestOrAbove)
        .WithName("DeleteClientDiagnosticReport")
        .WithTags(groupName);

        endpointRouteBuilder.MapGet("/api/admin/reports/server", async (
            [FromServices] ISender sender,
            CancellationToken cancellationToken) =>
        {
            var file = await sender.Send(new DownloadServerDiagnosticReportQuery(), cancellationToken);
            return Results.File(file.Bytes, MediaTypeNames.Application.Zip, file.FileName);
        })
        .RequireAuthorization(Policies.AdminOnly)
        .WithName("DownloadServerDiagnosticReport")
        .WithTags(groupName);
    }

    private static async ValueTask<object?> LimitBody(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var feature = context.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
            feature.MaxRequestBodySize = DiagnosticReportService.MaxArchiveBytes + (512 * 1024);

        return await next(context);
    }
}
