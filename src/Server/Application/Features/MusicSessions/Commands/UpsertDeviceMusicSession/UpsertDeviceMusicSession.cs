using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Domain.Entities.Users;
using K7.Shared.Dtos;

namespace K7.Server.Application.Features.MusicSessions.Commands.UpsertDeviceMusicSession;

[Authorize]
public record UpsertDeviceMusicSessionCommand(UpsertMusicSessionRequest Request) : IRequest;

public class UpsertDeviceMusicSessionCommandHandler(
    IApplicationDbContext context,
    IUser currentUser) : IRequestHandler<UpsertDeviceMusicSessionCommand>
{
    public async Task Handle(UpsertDeviceMusicSessionCommand request, CancellationToken cancellationToken)
    {
        var userId = Guard.Against.Null(currentUser.Id);
        var deviceId = request.Request.DeviceId;
        if (deviceId == Guid.Empty)
            throw new ForbiddenAccessException();

        var ownsDevice = await context.Devices
            .AsNoTracking()
            .AnyAsync(d => d.Id == deviceId && d.Users.Any(u => u.Id == userId), cancellationToken);
        if (!ownsDevice)
            throw new ForbiddenAccessException();

        var sharedProfileId = await currentUser.GetSharedProfileIdAsync(cancellationToken);
        var session = await FindAsync(userId, deviceId, sharedProfileId, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        if (request.Request.PositionOnly)
        {
            if (session is null)
                return;

            session.PositionSeconds = request.Request.Snapshot.PositionSeconds;
            session.UpdatedAt = now;
            await context.SaveChangesAsync(cancellationToken);
            return;
        }

        if (session is not null)
        {
            DeviceMusicSessionMapper.Apply(session, request.Request.Snapshot, now);
            await context.SaveChangesAsync(cancellationToken);
            return;
        }

        session = new DeviceMusicSession
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            DeviceId = deviceId,
            SharedProfileId = sharedProfileId
        };
        context.DeviceMusicSessions.Add(session);
        DeviceMusicSessionMapper.Apply(session, request.Request.Snapshot, now);

        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // A client that starts a new queue sends several snapshots at once. When no row exists
            // yet, they all miss the lookup and all insert, and the unique index on
            // (UserId, DeviceId, SharedProfileId) rejects every one but the first. Losing that
            // race is normal: drop the pending insert and write onto the winner's row.
            context.DeviceMusicSessions.Remove(session);

            var winner = await FindAsync(userId, deviceId, sharedProfileId, cancellationToken);
            if (winner is null)
                throw;

            DeviceMusicSessionMapper.Apply(winner, request.Request.Snapshot, now);
            await context.SaveChangesAsync(cancellationToken);
        }
    }

    private Task<DeviceMusicSession?> FindAsync(
        Guid userId,
        Guid deviceId,
        Guid? sharedProfileId,
        CancellationToken cancellationToken) =>
        context.DeviceMusicSessions.FirstOrDefaultAsync(
            s => s.UserId == userId
                 && s.DeviceId == deviceId
                 && s.SharedProfileId == sharedProfileId,
            cancellationToken);
}
