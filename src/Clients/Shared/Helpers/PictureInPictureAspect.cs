namespace K7.Clients.Shared.Helpers;

/// <summary>
/// Aspect ratio accepted by Android picture-in-picture (about 1:2.39 through 2.39:1).
/// </summary>
public static class PictureInPictureAspect
{
    public const double Min = 0.418410;
    public const double Max = 2.39;

    public static void GetRatio(int width, int height, out int ratioWidth, out int ratioHeight)
    {
        var ratio = width > 0 && height > 0 ? (double)width / height : 16d / 9d;
        if (ratio < Min)
            ratio = Min;
        else if (ratio > Max)
            ratio = Max;

        ratioWidth = Math.Max(1, (int)Math.Round(ratio * 1000d));
        ratioHeight = 1000;
    }
}
