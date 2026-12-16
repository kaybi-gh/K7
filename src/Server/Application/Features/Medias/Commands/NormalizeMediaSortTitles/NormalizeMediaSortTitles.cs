using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Helpers;
using Microsoft.Extensions.Logging;

namespace K7.Server.Application.Features.Medias.Commands.NormalizeMediaSortTitles;

/// <summary>
/// Rewrites stored sort titles that are not in their normalized form (<see cref="SortTitleText"/>).
/// Titles saved before sort titles were normalized kept their accents and a lower-case first
/// letter ("aventures de Pinocchio, Les", "Age" with an accent): the database orders them after
/// "Z", so a list sorted by title ended with them. Safe to run again: only values that change are
/// written, locked ones included (the order is the point of a sort title, its accents are not).
/// </summary>
/// <param name="BatchSize">Sort titles read per query.</param>
public record NormalizeMediaSortTitlesCommand(int BatchSize = 2000) : IRequest<int>;

public class NormalizeMediaSortTitlesCommandHandler(
    IApplicationDbContext context,
    ILogger<NormalizeMediaSortTitlesCommandHandler> logger)
    : IRequestHandler<NormalizeMediaSortTitlesCommand, int>
{
    public async Task<int> Handle(NormalizeMediaSortTitlesCommand request, CancellationToken cancellationToken)
    {
        var batchSize = Math.Max(1, request.BatchSize);
        var normalized = 0;
        Guid? after = null;

        while (true)
        {
            var query = context.Medias.AsNoTracking().Where(m => m.SortTitle != null);
            if (after is { } lastId)
                query = query.Where(m => m.Id.CompareTo(lastId) > 0);

            var batch = await query
                .OrderBy(m => m.Id)
                .Select(m => new { m.Id, m.SortTitle })
                .Take(batchSize)
                .ToListAsync(cancellationToken);
            if (batch.Count == 0)
                break;

            after = batch[^1].Id;
            foreach (var row in batch)
            {
                var value = SortTitleText.Normalize(row.SortTitle);
                if (string.Equals(value, row.SortTitle, StringComparison.Ordinal))
                    continue;

                await context.Medias
                    .Where(m => m.Id == row.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(m => m.SortTitle, value), cancellationToken);
                normalized++;
            }
        }

        if (normalized > 0)
            logger.LogInformation("Normalized {Count} media sort titles", normalized);

        return normalized;
    }
}
