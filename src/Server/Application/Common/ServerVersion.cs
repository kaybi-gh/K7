using System.Reflection;
using K7.Server.Domain.Common;

namespace K7.Server.Application.Common;

public static class ServerVersion
{
    /// <summary>The version of the running server, without the commit hash.</summary>
    public static string? Current { get; } = ClientAppVersion.Normalize(
        typeof(ServerVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);
}
