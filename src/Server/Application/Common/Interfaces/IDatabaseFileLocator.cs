namespace K7.Server.Application.Common.Interfaces;

public interface IDatabaseFileLocator
{
    /// <summary>Path of the database file. Null when the database is a server of its own.</summary>
    string? GetPath();
}
