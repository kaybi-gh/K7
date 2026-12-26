namespace K7.Server.Application.Common.Exceptions;

/// <summary>
/// Thrown when a video would have to be re-encoded while its library or the account does not allow it.
/// </summary>
/// <remarks>
/// Maps to 415 so a client can tell it apart from 422 (media still being prepared): retrying does
/// not help, only another device or another setting does.
/// </remarks>
public class VideoTranscodingDisabledException : Exception
{
    public const string ProblemType = "https://k7.media/problems/video-transcoding-disabled";

    public VideoTranscodingDisabledException()
        : base("This video needs transcoding for this device, and transcoding is turned off for its library or this account.")
    {
    }
}
