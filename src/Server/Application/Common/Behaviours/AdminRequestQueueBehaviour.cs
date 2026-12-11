using K7.Server.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Common.Behaviours;

/// <summary>
/// After a command marked <see cref="IChangesAdminRequestQueue"/> succeeded, tells the
/// connected administrators that what waits for them may have changed. It sits outside the
/// transaction, so the number they read again is the saved one. A failure to tell them never
/// fails the command.
/// </summary>
public class AdminRequestQueueBehaviour<TRequest, TResponse>(
    IMediaRequestNotifier notifier,
    ILogger<AdminRequestQueueBehaviour<TRequest, TResponse>> logger)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        var response = await next();
        if (request is not IChangesAdminRequestQueue)
            return response;

        try
        {
            await notifier.NotifyAdminRequestQueueChangedAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The administrators could not be told that their queue of requests changed");
        }

        return response;
    }
}
