using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Common.Security;
using K7.Server.Application.Common.Services;
using K7.Server.Application.Features.Discovery.Services;
using K7.Server.Application.Features.MediaIssues.Services;
using K7.Server.Domain.Constants;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Entities.Medias;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Discovery;
using ValidationException = K7.Server.Application.Common.Exceptions.ValidationException;
using ValidationFailure = FluentValidation.Results.ValidationFailure;

namespace K7.Server.Application.Features.MediaIssues.Commands.CreateMediaIssue;

/// <summary>
/// Reports a problem on a media of the catalog the account can open. The category and the
/// problem must fit the kind of media (<see cref="MediaIssueCatalog"/>), and a track is only
/// named for the sound or the subtitles of a movie or an episode. One account has one open
/// report of a problem on a media at a time: a second one is refused with
/// <see cref="MediaIssueErrorCodes.AlreadyReported"/>. There is no quota. The playback report
/// the client sent is linked only when it is one of the account.
/// </summary>
[Authorize(Roles = $"{Roles.User},{Roles.Administrator}")]
public record CreateMediaIssueCommand(
    Guid MediaId,
    string Category,
    string Problem,
    int? TrackIndex = null,
    string? TrackLabel = null,
    string? Comment = null,
    Guid? ClientReportId = null) : IRequest<MediaIssueDto>;

public class CreateMediaIssueCommandHandler(
    IApplicationDbContext context,
    IUser currentUser,
    IDiscoveryAccessService accessService,
    MediaAccessFilter accessFilter,
    MediaIssueReader reader,
    MediaIssueEventPublisher events,
    TimeProvider timeProvider)
    : IRequestHandler<CreateMediaIssueCommand, MediaIssueDto>
{
    public async Task<MediaIssueDto> Handle(CreateMediaIssueCommand command, CancellationToken cancellationToken)
    {
        if (currentUser.Id is not { } userId)
            throw new ForbiddenAccessException();

        var access = await accessService.GetAsync(cancellationToken);
        if (!access.Issues)
            throw new ForbiddenAccessException();

        // A media the account cannot open reads as missing, so its existence is not revealed.
        var visible = await accessFilter.ApplyAllAsync(context.Medias.AsNoTracking(), userId, currentUser.SharedProfileId, cancellationToken);
        var media = await visible.FirstOrDefaultAsync(m => m.Id == command.MediaId, cancellationToken)
            ?? throw new NotFoundException(command.MediaId.ToString(), nameof(BaseMedia));

        Check(media.Type, command);

        if (await IsReportedAsync(userId, media.Id, command.Problem, cancellationToken))
            throw new UnprocessableEntityException(MediaIssueErrorCodes.AlreadyReported);

        var clientReportId = command.ClientReportId is { } reportId
            && await context.ClientDiagnosticArchives.AsNoTracking().AnyAsync(a => a.Id == reportId && a.UserId == userId, cancellationToken)
                ? reportId
                : (Guid?)null;

        var (title, subtitle) = await MediaIssueSnapshot.DescribeAsync(context, media, cancellationToken);
        var picksTrack = MediaIssueCatalog.PicksTrack(media.Type, command.Category);
        var issue = new MediaIssue
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            MediaId = media.Id,
            MediaType = media.Type,
            Title = title,
            Subtitle = subtitle,
            Category = command.Category,
            Problem = command.Problem,
            TrackIndex = picksTrack ? command.TrackIndex : null,
            TrackLabel = picksTrack && command.TrackIndex is not null ? Trim(command.TrackLabel) : null,
            Comment = Trim(command.Comment),
            ClientReportId = clientReportId,
            Status = MediaIssueStatus.Open,
            ReportedAt = timeProvider.GetUtcNow()
        };

        context.MediaIssues.Add(issue);
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The database keeps one open report per account, media and problem.
            if (await IsReportedAsync(userId, media.Id, command.Problem, cancellationToken))
                throw new UnprocessableEntityException(MediaIssueErrorCodes.AlreadyReported);

            throw;
        }

        await events.PublishAsync(issue, cancellationToken);
        return await reader.ToDtoAsync(issue, cancellationToken);
    }

    /// <summary>What the validator cannot tell without the media: the category and the problem fit its kind.</summary>
    private static void Check(MediaType mediaType, CreateMediaIssueCommand command)
    {
        var failures = new List<ValidationFailure>();
        if (!MediaIssueCatalog.IsAllowed(mediaType, command.Category, command.Problem))
            failures.Add(new ValidationFailure(nameof(command.Problem), "This problem cannot be reported on this kind of media."));

        if (command.TrackIndex is not null && !MediaIssueCatalog.PicksTrack(mediaType, command.Category))
            failures.Add(new ValidationFailure(nameof(command.TrackIndex), "A track is only named for the sound or the subtitles of a movie or an episode."));

        if (failures.Count > 0)
            throw new ValidationException(failures);
    }

    private Task<bool> IsReportedAsync(Guid userId, Guid mediaId, string problem, CancellationToken cancellationToken) =>
        context.MediaIssues
            .AsNoTracking()
            .AnyAsync(
                i => i.UserId == userId
                    && i.MediaId == mediaId
                    && i.Problem == problem
                    && i.Status == MediaIssueStatus.Open,
                cancellationToken);

    private static string? Trim(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
