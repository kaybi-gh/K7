namespace K7.Server.Application.Common.Interfaces;

public interface IDeviceSessionBinder
{
    Task<string?> GetBindableAuthorizationIdAsync(CancellationToken cancellationToken = default);
}
