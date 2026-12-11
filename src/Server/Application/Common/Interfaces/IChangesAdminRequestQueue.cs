namespace K7.Server.Application.Common.Interfaces;

/// <summary>
/// Marks a command that may change what waits for an administrator without raising an event
/// of requests: a request taken back, a follow of a series started, accepted or stopped. Once
/// it succeeded, the connected administrators are told to read their number again.
/// </summary>
public interface IChangesAdminRequestQueue;
