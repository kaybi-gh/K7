using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Devices;
using K7.Server.Application.Services;
using K7.Server.Domain.Common;
using K7.Server.Domain.Entities.Devices;
using K7.Server.Domain.Enums;
using K7.Shared.Dtos.Requests;

namespace K7.Server.Application.Features.Devices.Commands.UpdateDevice;

public record UpdateDeviceCommand : IRequest
{
    public Guid Id { get; init; }
    public required UpdateDeviceRequest UpdateDeviceRequest { get; init; }
}

public class UpdateDeviceCommandHandler(
    IApplicationDbContext context,
    IHubPresenceTracker presenceTracker,
    IUser user,
    IIdentityService identityService) : IRequestHandler<UpdateDeviceCommand>
{
    public async Task Handle(UpdateDeviceCommand request, CancellationToken cancellationToken)
    {
        await DeviceCallerAccess.EnsureCallerCanAccessAsync(
            context, user, identityService, request.Id, cancellationToken);

        var entity = await context.Devices
            .FindAsync([request.Id], cancellationToken);

        Guard.Against.NotFound(request.Id, entity);

        var update = request.UpdateDeviceRequest;
        entity.DeviceName = update.DeviceName;
        entity.ClientType = update.ClientType;
        entity.DeviceType = update.DeviceType;
        entity.OperatingSystem = update.OperatingSystem;
        entity.OperatingSystemVersion = update.OperatingSystemVersion;
        entity.DisplayScreenHeight = update.DisplayScreenHeight;
        entity.DisplayScreenWidth = update.DisplayScreenWidth;
        entity.DisplayResolutionHeight = update.DisplayResolutionHeight;
        entity.DisplayResolutionWidth = update.DisplayResolutionWidth;
        entity.PlaybackCapabilities = new DevicePlaybackCapabilities
        {
            // The row already has the codec list. A startup probe often arrives empty
            // and must not replace it.
            SupportedMediaFormatIds = DeviceCapabilityIds.Resolve(
                update.PlaybackCapabilities.SupportedMediaFormatIds,
                entity.PlaybackCapabilities.SupportedMediaFormatIds),
            SupportedSubtitlesCodecs = update.PlaybackCapabilities.SupportedSubtitlesCodecs?.ToList() ?? [],
            SupportsHDR = update.PlaybackCapabilities.SupportsHDR
        };
        entity.LastSeen = DateTimeOffset.UtcNow;
        entity.AppVersion = ClientAppVersion.Normalize(update.AppVersion);
        entity.InstallSource = AppInstallSources.Normalize(update.InstallSource);

        if (update.ClientType == ClientType.Native && update.NativeDeviceDetails is not null)
        {
            entity.NativeDeviceDetails = new NativeDeviceDetails
            {
                RawDeviceType = update.NativeDeviceDetails.RawDeviceType,
                RawIdiom = update.NativeDeviceDetails.RawIdiom,
                RawManufacturer = update.NativeDeviceDetails.RawManufacturer,
                RawModel = update.NativeDeviceDetails.RawModel,
                RawName = update.NativeDeviceDetails.RawName,
                RawPlatform = update.NativeDeviceDetails.RawPlatform,
                RawVersion = update.NativeDeviceDetails.RawVersion
            };
            entity.WebDeviceDetails = null;
        }
        else if (update.ClientType == ClientType.Web && update.WebDeviceDetails is not null)
        {
            entity.WebDeviceDetails = new WebDeviceDetails
            {
                Browser = update.WebDeviceDetails.Browser,
                RawUserAgent = update.WebDeviceDetails.RawUserAgent,
                RawBrowserName = update.WebDeviceDetails.RawBrowserName,
                RawBrowserVersion = update.WebDeviceDetails.RawBrowserVersion,
                RawOperatingSystemName = update.WebDeviceDetails.RawOperatingSystemName,
                RawOperatingSystemVersion = update.WebDeviceDetails.RawOperatingSystemVersion,
                RawOperatingSystemVersionName = update.WebDeviceDetails.RawOperatingSystemVersionName,
                RawPlatformType = update.WebDeviceDetails.RawPlatformType,
                RawEngineName = update.WebDeviceDetails.RawEngineName,
                RawEngineVersion = update.WebDeviceDetails.RawEngineVersion
            };
            entity.NativeDeviceDetails = null;
        }

        await context.SaveChangesAsync(cancellationToken);

        // Keep remote-device picker labels in sync with /admin/devices.
        if (presenceTracker.TryGetDevice(request.Id, out var connection))
        {
            var deviceName = string.IsNullOrWhiteSpace(update.DeviceName)
                ? connection.DeviceName
                : update.DeviceName.Trim();
            presenceTracker.UpdateDevice(request.Id, connection with
            {
                DeviceName = deviceName,
                DeviceType = update.DeviceType.ToString()
            });
        }
    }
}
