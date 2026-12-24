using K7.Shared.Dtos.Entities.Medias;

namespace K7.Shared.Dtos.Devices;

public record DevicePlaybackCapabilitiesDto
{
    public required IReadOnlyList<MediaFormatDto> SupportedMediaFormats { get; init; }
    public required IReadOnlyList<string> SupportedSubtitlesCodecs { get; init; }
    public bool SupportsHDR { get; init; }

    /// <summary>Decoder profile and audio output tokens the device sent next to its formats.</summary>
    public IReadOnlyList<string> CapabilityTokens { get; init; } = [];
}
