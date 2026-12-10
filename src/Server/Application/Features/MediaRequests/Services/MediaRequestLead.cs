using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Discovery;

namespace K7.Server.Application.Features.MediaRequests.Services;

/// <summary>
/// The account that leads a request (<see cref="MediaRequest.UserId"/>) going away: the author
/// withdrawing, or its account deleted. The earliest other account waiting takes the request,
/// with the albums an artist brought and the follows of a series it started; the request goes
/// only with its last account.
/// </summary>
public static class MediaRequestLead
{
    /// <summary>
    /// Takes <paramref name="leavingUserId"/> out of <paramref name="request"/> (its
    /// participants loaded) and hands what it led to the earliest other account. False, and
    /// nothing changed, when nobody else waits for the request.
    /// </summary>
    public static async Task<bool> HandOverAsync(
        IApplicationDbContext context,
        MediaRequest request,
        Guid leavingUserId,
        CancellationToken cancellationToken = default)
    {
        var next = request.Participants
            .Where(p => p.UserId != leavingUserId)
            .OrderBy(p => p.JoinedAt)
            .Select(p => (Guid?)p.UserId)
            .FirstOrDefault();
        if (request.UserId == leavingUserId && next is null)
            return false;

        foreach (var own in request.Participants.Where(p => p.UserId == leavingUserId).ToList())
            context.MediaRequestParticipants.Remove(own);

        if (request.UserId != leavingUserId || next is not { } lead)
            return true;

        request.UserId = lead;
        var albums = await context.MediaRequests
            .Where(r => r.ParentRequestId == request.Id && r.UserId == leavingUserId)
            .ToListAsync(cancellationToken);
        foreach (var album in albums)
            album.UserId = lead;

        var follows = await context.SerieFollows
            .Where(f => f.RequestId == request.Id && f.UserId == leavingUserId)
            .ToListAsync(cancellationToken);
        foreach (var follow in follows)
            follow.UserId = lead;

        return true;
    }

    /// <summary>
    /// Before an account is deleted: every request it leads that another account waits for is
    /// handed over. The others go with the account (cascade), as before.
    /// </summary>
    public static async Task HandOverAllAsync(IApplicationDbContext context, Guid userId, CancellationToken cancellationToken = default)
    {
        var led = await context.MediaRequests
            .Include(r => r.Participants)
            .Where(r => r.ParentRequestId == null && r.UserId == userId && r.Participants.Any(p => p.UserId != userId))
            .ToListAsync(cancellationToken);
        foreach (var request in led)
            await HandOverAsync(context, request, userId, cancellationToken);
    }
}
