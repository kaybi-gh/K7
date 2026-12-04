namespace K7.Server.Domain.Enums;

public enum DiagnosticIssue
{
    OrphanFile,
    UnidentifiedFile,
    MissingFileMetadata,
    MissingHlsSegments,
    MissingPictures,
    MissingMetadata,
    MissingExternalId,
    StaleMetadata,
    MissingAudioAnalysis,
    MissingFiles,
    InaccessiblePath,
    MissingMembers,
    MissingChapters,
    MissingThemeSong,
    MissingIntroOutro,
    DuplicateExternalId,
    SuspectedDuplicateMedia,
    MusicIdentificationReview
}
