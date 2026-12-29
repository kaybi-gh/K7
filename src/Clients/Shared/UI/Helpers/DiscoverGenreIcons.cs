using K7.Server.Domain.Enums;

namespace K7.Clients.Shared.UI.Helpers;

/// <summary>The icon of a genre of the Discover page, from its identifier: a TMDB number, or the tag of a music genre.</summary>
public static class DiscoverGenreIcons
{
    public static string For(MediaType mediaType, string? genreId) => genreId switch
    {
        "28" or "10759" => "fire",
        "12" => "compass",
        "16" => "magic-wand",
        "35" => "smiley",
        "80" => "fingerprint",
        "99" => "globe-hemisphere-west",
        "18" => "mask-sad",
        "10751" => "users-three",
        "14" => "sparkle",
        "36" => "scroll",
        "27" => "ghost",
        "10402" => "music-notes",
        "9648" => "detective",
        "10749" => "heart",
        "878" or "10765" => "planet",
        "10770" => "television",
        "53" => "knife",
        "10752" => "shield",
        "37" => "horse",
        "10762" => "baby",
        "10763" => "newspaper",
        "10764" => "video-camera",
        "10766" => "heart-break",
        "10767" => "chat-circle",
        "10768" => "flag",
        "alternative rock" or "indie rock" or "rock" or "folk" or "country" or "blues" => "guitar",
        "hard rock" or "heavy metal" or "metal" or "punk" => "lightning",
        "electronic" or "house" or "techno" or "drum and bass" => "equalizer",
        "ambient" or "trip hop" => "waveform",
        "hip hop" or "r&b" or "soul" or "chanson" => "microphone-stage",
        "classical" or "jazz" => "piano-keys",
        "disco" or "funk" => "disco-ball",
        "k-pop" or "pop" => "star",
        "latin" or "reggae" => "sun",
        "soundtrack" => "film-slate",
        _ => mediaType == MediaType.MusicAlbum ? "music-note" : "film-strip"
    };
}
