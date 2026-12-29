using K7.Server.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace K7.Server.Infrastructure.Database.Context.Data;

internal sealed class DatabaseFileLocator(ApplicationDbContext context) : IDatabaseFileLocator
{
    public string? GetPath()
    {
        if (!context.Database.IsSqlite())
            return null;

        var source = context.Database.GetDbConnection().DataSource;
        return string.IsNullOrEmpty(source) || source == ":memory:" ? null : Path.GetFullPath(source);
    }
}
