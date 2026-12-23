namespace K7.Shared.Constants;

/// <summary>
/// The interface settings an account chooses or leaves to the server. From
/// <see cref="MediaPages"/> on, each is a whole page: the first change makes all of it personal.
/// </summary>
public static class InterfaceSettingNames
{
    public const string Language = "language";
    public const string Theme = "theme";
    public const string Corners = "corners";
    public const string MediaPages = "mediaPages";
    public const string MusicPlayer = "musicPlayer";
    public const string VideoPlayer = "videoPlayer";
    public const string Cards = "cards";
    public const string Navigation = "navigation";
    public const string Home = "home";
    public const string Explore = "explore";
    public const string MySpace = "mySpace";

    public static IReadOnlyList<string> All { get; } =
        [Language, Theme, Corners, MediaPages, MusicPlayer, VideoPlayer, Cards, Navigation, Home, Explore, MySpace];
}
