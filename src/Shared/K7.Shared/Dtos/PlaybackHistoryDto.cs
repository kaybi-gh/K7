namespace K7.Shared.Dtos;

public sealed record PlaybackHistoryItemDto
{
    public Guid ReferenceId { get; init; }
    public Guid MediaId { get; init; }
    public string? MediaTitle { get; init; }
    /// <summary>Title of the media alone, without its serie or its artist. Null from an older server.</summary>
    public string? MediaName { get; init; }
    /// <summary>Artist, serie and episode code, or year.</summary>
    public string? MediaDetail { get; init; }
    public string? MediaType { get; init; }
    public string? MediaUrl { get; init; }
    /// <summary>Serie and season of an episode.</summary>
    public Guid? SerieId { get; init; }
    public int? SeasonNumber { get; init; }
    /// <summary>Album and artist of a track.</summary>
    public Guid? AlbumId { get; init; }
    public Guid? ArtistId { get; init; }
    /// <summary>Rating given by the one who reads the history, not by the one who played.</summary>
    public int? UserRating { get; init; }
    public string? LibraryName { get; init; }
    public string? ImageUrl { get; init; }
    /// <summary>Backdrop of a movie, when it has one.</summary>
    public string? WideImageUrl { get; init; }
    public DateTime StartedAt { get; init; }
    public DateTime? StoppedAt { get; init; }
    public double TotalWatchedSeconds { get; init; }
    public int SegmentCount { get; init; }
    public string? DeviceName { get; init; }
    public string? DeviceClient { get; init; }
    public string? DeviceType { get; init; }
    public bool IsCompleted { get; init; }
    public bool IsSkipped { get; init; }
    public string? UserName { get; init; }
    public Guid? SharedProfileId { get; init; }
    public string? SharedProfileName { get; init; }
    public bool CanReassign { get; init; }
    public bool CanDelete { get; init; }
    public StreamQualityDto? StreamQuality { get; init; }
}

public sealed record StreamQualityDto
{
    public bool? IsTranscode { get; init; }
    public string? VideoDecision { get; init; }
    public string? AudioDecision { get; init; }
    public string? TranscodeReason { get; init; }
    public string? SourceResolution { get; init; }
    public string? SourceVideoCodec { get; init; }
    public string? SourceAudioCodec { get; init; }
    public string? StreamVideoCodec { get; init; }
    public string? StreamAudioCodec { get; init; }
    public string? Resolution { get; init; }
    public string? VideoCodec { get; init; }
    public string? AudioCodec { get; init; }
    public int? Bitrate { get; init; }
    public string? AudioTrackLanguage { get; init; }
    public string? AudioTrackTitle { get; init; }
    public string? AudioChannelLayout { get; init; }
    public string? SubtitleTrackLanguage { get; init; }
    public string? SubtitleTrackTitle { get; init; }
}

public sealed record PlaybackHistoryPageDto
{
    public IReadOnlyList<PlaybackHistoryItemDto> Items { get; init; } = [];
    public int TotalCount { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
}
