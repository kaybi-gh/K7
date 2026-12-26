using Ardalis.GuardClauses;
using K7.Server.Application.Common.Exceptions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Web.Infrastructure;

public class CustomExceptionHandler : IExceptionHandler
{
    private readonly Dictionary<Type, Func<HttpContext, Exception, CancellationToken, Task>> _exceptionHandlers;

    public CustomExceptionHandler()
    {
        _exceptionHandlers = new()
        {
            { typeof(ValidationException), HandleValidationException },
            { typeof(NotFoundException), HandleNotFoundException },
            { typeof(UnauthorizedAccessException), HandleUnauthorizedAccessException },
            { typeof(ForbiddenAccessException), HandleForbiddenAccessException },
            { typeof(ConcurrentStreamQuotaExceededException), HandleConcurrentStreamQuotaExceededException },
            { typeof(PeerServerUnavailableException), HandlePeerServerUnavailableException },
            { typeof(UnprocessableEntityException), HandleUnprocessableEntityException },
            { typeof(VideoTranscodingDisabledException), HandleVideoTranscodingDisabledException },
            { typeof(BadHttpRequestException), HandleBadRequestException },
            { typeof(HttpRequestException), HandleBadGatewayException },
            { typeof(DbUpdateConcurrencyException), HandleConcurrencyException },
        };
    }

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (IsAntiforgeryFormAccessException(exception))
        {
            await HandleAntiforgeryFormAccessException(httpContext, cancellationToken);
            return true;
        }

        var current = exception;
        while (current is not null)
        {
            var exceptionType = current.GetType();
            foreach (var (registeredType, handler) in _exceptionHandlers)
            {
                if (!registeredType.IsAssignableFrom(exceptionType))
                    continue;

                await handler.Invoke(httpContext, current, cancellationToken);
                return true;
            }

            current = current.InnerException;
        }

        var path = httpContext.Request.Path.Value;
        if (path is not null && path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
        {
            httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await httpContext.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "An unexpected error occurred.",
                Type = "https://tools.ietf.org/html/rfc7231#section-6.6.1"
            }, cancellationToken);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Reading <c>Request.Form</c> after an invalid antiforgery verdict throws
    /// <see cref="InvalidOperationException"/>. Prefer a recoverable response over
    /// the empty exception-handler pipeline (which otherwise surfaces as 404/500).
    /// </summary>
    internal static bool IsAntiforgeryFormAccessException(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is not InvalidOperationException)
                continue;

            if (current.Message.Contains("anti-forgery token", StringComparison.OrdinalIgnoreCase)
                || current.Message.Contains("IAntiforgeryValidationFeature", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static Task HandleAntiforgeryFormAccessException(HttpContext httpContext, CancellationToken cancellationToken)
    {
        var path = httpContext.Request.Path.Value ?? "/";
        if (path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
        {
            httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
            return httpContext.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid anti-forgery token",
                Type = "https://tools.ietf.org/html/rfc7231#section-6.5.1"
            }, cancellationToken);
        }

        // Auth SSR forms (sign-in / 2FA): reload as GET so Custom Tabs get a fresh token.
        if (!httpContext.Response.HasStarted
            && (path.StartsWith("/sign-in", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/sign-up", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/setup", StringComparison.OrdinalIgnoreCase)
                || path.StartsWith("/welcome", StringComparison.OrdinalIgnoreCase)))
        {
            var location = path + httpContext.Request.QueryString.Value;
            httpContext.Response.Redirect(location);
            return Task.CompletedTask;
        }

        httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
        return Task.CompletedTask;
    }

    private static Task HandleValidationException(HttpContext httpContext, Exception ex, CancellationToken cancellationToken)
    {
        var exception = (ValidationException)ex;

        httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;

        return httpContext.Response.WriteAsJsonAsync(new ValidationProblemDetails(exception.Errors)
        {
            Status = StatusCodes.Status400BadRequest,
            Type = "https://tools.ietf.org/html/rfc7231#section-6.5.1"
        }, cancellationToken);
    }

    private static Task HandleNotFoundException(HttpContext httpContext, Exception ex, CancellationToken cancellationToken)
    {
        var exception = (NotFoundException)ex;

        httpContext.Response.StatusCode = StatusCodes.Status404NotFound;

        return httpContext.Response.WriteAsJsonAsync(new ProblemDetails()
        {
            Status = StatusCodes.Status404NotFound,
            Type = "https://tools.ietf.org/html/rfc7231#section-6.5.4",
            Title = "The specified resource was not found.",
            Detail = exception.Message
        }, cancellationToken);
    }

    private static Task HandleUnauthorizedAccessException(HttpContext httpContext, Exception ex, CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = StatusCodes.Status401Unauthorized;

        return httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status401Unauthorized,
            Title = "Unauthorized",
            Type = "https://tools.ietf.org/html/rfc7235#section-3.1"
        }, cancellationToken);
    }

    private static Task HandleForbiddenAccessException(HttpContext httpContext, Exception ex, CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = StatusCodes.Status403Forbidden;

        return httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status403Forbidden,
            Title = "Forbidden",
            Detail = (ex as ForbiddenAccessException)?.Code,
            Type = "https://tools.ietf.org/html/rfc7231#section-6.5.3"
        }, cancellationToken);
    }

    private static Task HandleConcurrentStreamQuotaExceededException(HttpContext httpContext, Exception ex, CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        return Task.CompletedTask;
    }

    private static Task HandlePeerServerUnavailableException(HttpContext httpContext, Exception ex, CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;

        return httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status503ServiceUnavailable,
            Title = "Service Unavailable",
            Detail = ex.Message,
            Type = "https://tools.ietf.org/html/rfc7231#section-6.6.4"
        }, cancellationToken);
    }

    private static Task HandleUnprocessableEntityException(HttpContext httpContext, Exception ex, CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = StatusCodes.Status422UnprocessableEntity;

        // A media awaiting its probe gets its own problem type: it is a transient, expected state that a
        // client should surface as "being prepared" and retry, unlike a genuine unprocessable request.
        if (ex is MediaNotReadyException mediaNotReady)
        {
            return httpContext.Response.WriteAsJsonAsync(new ProblemDetails
            {
                Status = StatusCodes.Status422UnprocessableEntity,
                Type = MediaNotReadyException.ProblemType,
                Title = "Media is not ready for playback yet.",
                Detail = mediaNotReady.Message,
                Extensions = { ["indexedFileId"] = mediaNotReady.IndexedFileId }
            }, cancellationToken);
        }

        return httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status422UnprocessableEntity,
            Type = "https://tools.ietf.org/html/rfc4918#section-11.2",
            Title = "Unprocessable entity",
            Detail = ex.Message
        }, cancellationToken);
    }

    private static Task HandleVideoTranscodingDisabledException(HttpContext httpContext, Exception ex, CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = StatusCodes.Status415UnsupportedMediaType;

        return httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status415UnsupportedMediaType,
            Type = VideoTranscodingDisabledException.ProblemType,
            Title = "Video transcoding is turned off.",
            Detail = ex.Message
        }, cancellationToken);
    }

    private static Task HandleBadRequestException(HttpContext httpContext, Exception ex, CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;

        return httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Type = "https://tools.ietf.org/html/rfc7231#section-6.5.3",
            Title = "Bad request",
            Detail = ex.Message
        }, cancellationToken);
    }

    private static Task HandleBadGatewayException(HttpContext httpContext, Exception ex, CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = StatusCodes.Status502BadGateway;

        return httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status502BadGateway,
            Type = "https://tools.ietf.org/html/rfc7231#section-6.6.3",
            Title = "Bad Gateway",
            Detail = "The remote server is unreachable."
        }, cancellationToken);
    }

    private static Task HandleConcurrencyException(HttpContext httpContext, Exception ex, CancellationToken cancellationToken)
    {
        httpContext.Response.StatusCode = StatusCodes.Status409Conflict;

        return httpContext.Response.WriteAsJsonAsync(new ProblemDetails
        {
            Status = StatusCodes.Status409Conflict,
            Type = "https://tools.ietf.org/html/rfc7231#section-6.5.8",
            Title = "Conflict",
            Detail = "The resource was modified by another request. Please retry."
        }, cancellationToken);
    }
}
