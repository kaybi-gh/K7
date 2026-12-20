using System.Net;
using K7.Server.Application.Common.Configuration;
using K7.Server.Application.Common.Exceptions;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.BackgroundTasks.Commands.CreateBackgroundTask;
using K7.Server.Application.Features.MetadataPictures.Commands.GenerateMetadataPictureVariants;
using K7.Server.Application.Features.MetadataPictures.Services;
using K7.Server.Application.Helpers;
using K7.Server.Application.Services;
using K7.Server.Domain.Entities;
using K7.Server.Domain.Enums;
using K7.Server.Domain.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace K7.Server.Application.Features.MetadataPictures.Commands.DownloadMetadataPictureFromProvider;

public record DownloadMetadataPictureFromProviderCommand : IRequest
{
    public required Guid Id { get; set; }
}

public class DownloadMetadataPictureFromProviderCommandHandler : IRequestHandler<DownloadMetadataPictureFromProviderCommand>
{
    private readonly IApplicationDbContext _context;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IImageProcessor _imageProcessor;
    private readonly ISender _sender;
    private readonly PathsConfiguration _pathsConfiguration;
    private readonly OutboundRateLimiter _rateLimiter;
    private readonly MetadataProviderCooldownStore _metadataProviderCooldownStore;
    private readonly MediaPictureReadyNotifier _pictureReadyNotifier;
    private readonly MetadataPictureDeletionService _pictureDeletionService;
    private readonly IBackgroundTaskExecutionContext _taskExecutionContext;
    private readonly ILogger<DownloadMetadataPictureFromProviderCommandHandler> _logger;

    public DownloadMetadataPictureFromProviderCommandHandler(
        IApplicationDbContext context,
        IHttpClientFactory httpClientFactory,
        IImageProcessor imageProcessor,
        ISender sender,
        IOptions<PathsConfiguration> pathsConfiguration,
        OutboundRateLimiter rateLimiter,
        MetadataProviderCooldownStore metadataProviderCooldownStore,
        MediaPictureReadyNotifier pictureReadyNotifier,
        MetadataPictureDeletionService pictureDeletionService,
        IBackgroundTaskExecutionContext taskExecutionContext,
        ILogger<DownloadMetadataPictureFromProviderCommandHandler> logger)
    {
        _context = context;
        _httpClientFactory = httpClientFactory;
        _imageProcessor = imageProcessor;
        _sender = sender;
        _pathsConfiguration = pathsConfiguration.Value;
        _rateLimiter = rateLimiter;
        _metadataProviderCooldownStore = metadataProviderCooldownStore;
        _pictureReadyNotifier = pictureReadyNotifier;
        _pictureDeletionService = pictureDeletionService;
        _taskExecutionContext = taskExecutionContext;
        _logger = logger;
    }

    public async Task Handle(DownloadMetadataPictureFromProviderCommand request, CancellationToken cancellationToken)
    {
        var entity = await _context.MetadataPictures
            .Include(p => p.Variants)
            .FirstOrDefaultAsync(x => x.Id == request.Id, cancellationToken);

        // Picture may have been replaced/removed (e.g. cast refresh) while this task was queued.
        if (entity is null)
        {
            _logger.LogInformation(
                "Metadata picture {PictureId} no longer exists; cancelling download",
                request.Id);
            _taskExecutionContext.Cancel("Metadata picture no longer exists.");
            return;
        }

        try
        {
            var basePath = _pathsConfiguration.Metadatas;

            var subDirectory = entity switch
            {
                { PersonId: not null } => Path.Combine("persons", $"{entity.PersonId}"),
                { PersonRoleId: not null } => Path.Combine("person-roles", $"{entity.PersonRoleId}"),
                { MediaId: not null } => Path.Combine("medias", $"{entity.MediaId}"),
                { PlaylistId: not null } => Path.Combine("playlists", $"{entity.PlaylistId}"),
                { CollectionId: not null } => Path.Combine("collections", $"{entity.CollectionId}"),
                { LibraryGroupId: not null } => Path.Combine("library-groups", $"{entity.LibraryGroupId}"),
                { UserId: not null } => Path.Combine("users", $"{entity.UserId}"),
                { SharedProfileId: not null } => Path.Combine("shared-profiles", $"{entity.SharedProfileId}"),
                { MediaRequestId: not null } => Path.Combine("media-requests", $"{entity.MediaRequestId}"),
                _ => null
            };

            if (subDirectory is null)
            {
                _logger.LogWarning(
                    "Metadata picture {PictureId} has no downloadable owner; cancelling download",
                    entity.Id);
                _taskExecutionContext.Cancel("No valid metadata id found.");
                return;
            }

            var directory = Path.Combine(basePath, subDirectory);

            await _rateLimiter.WaitAsync(entity.OriginalRemoteUri!.Host, cancellationToken);

            using var httpClient = _httpClientFactory.CreateClient(DependencyInjection.MetadataPictureDownloadClient);
            using var response = await httpClient.GetAsync(entity.OriginalRemoteUri.OriginalString, cancellationToken);

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retryAfter = response.Headers.RetryAfter?.Delta
                    ?? TimeSpan.FromSeconds(5);
                var host = entity.OriginalRemoteUri.Host;
                var provider = MetadataProviderHostMapper.FromHost(host);
                _rateLimiter.ReportRetryAfter(host, retryAfter);
                _metadataProviderCooldownStore.Report(provider, retryAfter);
                throw new ProviderRateLimitedException(provider, retryAfter);
            }

            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden)
            {
                _logger.LogWarning(
                    "Remote metadata picture unavailable ({StatusCode}) for {PictureId} at {Uri}",
                    (int)response.StatusCode,
                    entity.Id,
                    entity.OriginalRemoteUri);

                _pictureDeletionService.Remove(entity);
                await _context.SaveChangesAsync(cancellationToken);
                _taskExecutionContext.Cancel(
                    $"Remote metadata picture unavailable ({(int)response.StatusCode}): {entity.OriginalRemoteUri}");
                return;
            }

            response.EnsureSuccessStatusCode();

            var contentType = response.Content.Headers.ContentType?.MediaType;
            var downloadedExtension = MetadataImageUrlHelper.GetExtensionFromContentType(contentType)
                ?? Path.GetExtension(entity.OriginalRemoteUri.LocalPath);

            if (string.IsNullOrEmpty(downloadedExtension))
                downloadedExtension = ".jpg";

            var tempFilePath = Path.Combine(directory, $"{entity.Id}{downloadedExtension}");
            var imageData = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            var file = new FileInfo(tempFilePath);
            file.Directory?.Create();
            await File.WriteAllBytesAsync(tempFilePath, imageData, cancellationToken);

            // Keep the downloaded source as-is. GenerateMetadataPictureVariants converts
            // the original to WebP after resizing variants from this file (single encode).
            var isSvg = _imageProcessor.IsSvgFile(tempFilePath)
                || MetadataImageUrlHelper.IsVectorContentType(contentType);
            if (isSvg && !string.Equals(downloadedExtension, ".svg", StringComparison.OrdinalIgnoreCase))
            {
                var svgPath = Path.Combine(directory, $"{entity.Id}.svg");
                File.Move(tempFilePath, svgPath, overwrite: true);
                tempFilePath = svgPath;
            }

            entity.LocalPath = tempFilePath;

            var dimensions = _imageProcessor.TryGetImageDimensions(entity.LocalPath);
            if (dimensions is not null)
            {
                entity.OriginalWidth = dimensions.Value.Width;
                entity.OriginalHeight = dimensions.Value.Height;
            }

            await _context.SaveChangesAsync(cancellationToken);

            await _pictureReadyNotifier.NotifyIfMediaPictureReadyAsync(entity.Id, cancellationToken);

            if (entity.Type != MetadataPictureType.Thumbnail)
            {
                await _sender.Send(new CreateBackgroundTaskCommand
                {
                    Request = new GenerateMetadataPictureVariantsCommand
                    {
                        MetadataPictureId = entity.Id
                    },
                    TargetEntityId = entity.Id,
                    TargetEntityTypeName = nameof(MetadataPicture),
                    Lane = BackgroundTaskLane.ImageProcessing,
                    WorkClass = BackgroundTaskWorkClass.Polish,
                    TriggeredBy = BackgroundTaskTriggeredBy.System,
                    MaxAttempts = 3
                }, cancellationToken);
            }
        }
        catch (HttpRequestException ex)
        {
            throw new HttpRequestException($"Failed to download remote metadata picture: {ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (ex.InnerException is TimeoutException)
        {
            throw new TimeoutException($"Timed out downloading remote metadata picture from {entity.OriginalRemoteUri?.Host}.", ex);
        }
        catch (IOException ex)
        {
            throw new IOException($"Failed to save remote metadata picture to file: {ex.Message}", ex);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Unexpected error while downloading remote metadata picture: {ex.Message}", ex);
        }
    }
}
