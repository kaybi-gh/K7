using K7.Server.Application.Common.Exceptions;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Common.Behaviours;

public class UnhandledExceptionBehaviour<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    private readonly ILogger<TRequest> _logger;

    public UnhandledExceptionBehaviour(ILogger<TRequest> logger)
    {
        _logger = logger;
    }

    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        try
        {
            return await next();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Client cancelled the HTTP request - expected behavior, don't log as error
            throw;
        }
        catch (Exception ex) when (IsRefusal(ex))
        {
            // The request was refused on purpose and the caller reads why in the answer: not a fault of the server.
            _logger.LogInformation("K7.Server Request: {Name} refused ({Refusal}): {Reason}", typeof(TRequest).Name, ex.GetType().Name, ex.Message);

            throw;
        }
        catch (Exception ex)
        {
            var requestName = typeof(TRequest).Name;

            _logger.LogError(ex, "K7.Server Request: Unhandled Exception for Request {Name} {@Request}", requestName, request);

            throw;
        }
    }

    private static bool IsRefusal(Exception exception) =>
        exception is UnprocessableEntityException or ForbiddenAccessException or Exceptions.ValidationException or NotFoundException;
}
