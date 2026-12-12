using FFMpegCore;
using K7.Server.Application.Common.Configuration;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Domain.Entities.Metadatas.External;
using K7.Server.Domain.Interfaces;
using K7.Server.Infrastructure.MediaProcessing.MetadataProvider;
using K7.Server.Infrastructure.MediaProcessing.MetadataProvider.Tvdb;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TMDbLib.Client;

namespace K7.Server.Infrastructure.MediaProcessing;

public static class DependencyInjection
{
    public static IServiceCollection AddMediaProcessingServices(this IServiceCollection services)
    {
        services.AddSingleton<IMediaAnalysisService, MediaAnalysisService>();
        services.AddSingleton<IFfmpegCapabilitiesService, FfmpegCapabilitiesService>();
        services.AddSingleton<IMediaTranscoder, MediaTranscoder>();
        services.AddSingleton<IOpenSubsonicAudioTranscoder, OpenSubsonicAudioTranscoder>();
        services.AddSingleton<IImageProcessor, ImageProcessor>();
        services.AddSingleton<ITranscodeJobManager, TranscodeJobManager>();
        services.AddSingleton<IAudioTagReader, TagLibAudioTagReader>();
        services.AddSingleton<IWaveformGenerator, FfmpegWaveformGenerator>();
        services.AddSingleton<IFadeAnalyzer, FfmpegFadeAnalyzer>();
        services.AddSingleton<ILoudnessAnalyzer, FfmpegLoudnessAnalyzer>();
        services.AddSingleton<IChromaprintService, ChromaprintService>();
        services.AddSingleton<ISegmentDetectionService, SegmentDetectionService>();
        services.AddScoped<IThemeSongService, ThemeSongService>();
        services.AddSingleton<IEpisodeStillGenerator, EpisodeStillGenerator>();
        services.AddHostedService<TranscodeJobCleanupService>();
        services.AddSingleton(_ => new TMDbClient("8e7586ad850237f5d506d8789f4c3936"));
        services.AddHostedService<TmdbClientConfigurationHostedService>();
        services.AddSingleton<IExternalTrendingProvider, TmdbTrendingProvider>();
        services.AddSingleton<IExternalCatalogProvider, TmdbExternalCatalogProvider>();
        services.AddSingleton<ITmdbIdFinder, TmdbIdFinder>();

        // MusicBrainz, ListenBrainz and Wikidata, for the music the server does not have. The
        // list of new releases is several megabytes long: it gets more time than a lookup.
        services.AddHttpClient<IExternalMusicCatalogProvider, MusicBrainzExternalCatalogProvider>(client =>
            client.Timeout = TimeSpan.FromSeconds(60));

        // The copy of MusicBrainz that Lidarr asks. It answers at once or not at all: a short
        // wait, then MusicBrainz is asked.
        services.AddSingleton<LidarrMirrorHealth>();
        services.AddHttpClient<LidarrMetadataMirror>(client => client.Timeout = TimeSpan.FromSeconds(8));

        // Thirty seconds of each track of an album, an extra the page does without when
        // Deezer is slow.
        services.AddHttpClient<IMusicPreviewProvider, DeezerPreviewProvider>(client => client.Timeout = TimeSpan.FromSeconds(8));
        services.AddHttpClient<TvdbAuthenticationService>();
        services.AddScoped<TMDbMetadataProvider>();
        services.AddScoped<IMetadataProvider<ExternalMovieMetadata>>(sp => sp.GetRequiredService<TMDbMetadataProvider>());
        services.AddKeyedScoped<IMetadataProvider<ExternalMovieMetadata>>("tmdb", (sp, _) => sp.GetRequiredService<TMDbMetadataProvider>());
        services.AddKeyedScoped<IMetadataProvider<ExternalMovieMetadata>>("imdb", (sp, _) => sp.GetRequiredService<TMDbMetadataProvider>());
        services.AddScoped<ISearchableMetadataProvider>(sp => sp.GetRequiredService<TMDbMetadataProvider>());
        services.AddScoped<IMetadataProviderInfo>(sp => sp.GetRequiredService<TMDbMetadataProvider>());
        services.AddScoped<IPersonMetadataProvider>(sp => sp.GetRequiredService<TMDbMetadataProvider>());
        services.AddScoped<IMetadataImageProvider>(sp => sp.GetRequiredService<TMDbMetadataProvider>());
        services.AddScoped<IPersonImageProvider>(sp => sp.GetRequiredService<TMDbMetadataProvider>());
        services.AddScoped<MusicBrainzPersonMetadataProvider>();
        services.AddScoped<IPersonMetadataProvider>(sp => sp.GetRequiredService<MusicBrainzPersonMetadataProvider>());
        services.AddScoped<IPersonImageProvider>(sp => sp.GetRequiredService<MusicBrainzPersonMetadataProvider>());
        services.AddScoped<TMDbSerieMetadataProvider>();
        services.AddKeyedScoped<ISerieMetadataProvider>("tmdb", (sp, _) => sp.GetRequiredService<TMDbSerieMetadataProvider>());
        services.AddKeyedScoped<ISerieMetadataProvider>("imdb", (sp, _) => sp.GetRequiredService<TMDbSerieMetadataProvider>());
        services.AddScoped<ISearchableMetadataProvider>(sp => sp.GetRequiredService<TMDbSerieMetadataProvider>());
        services.AddScoped<IMetadataImageProvider>(sp => sp.GetRequiredService<TMDbSerieMetadataProvider>());
        services.AddHttpClient<TvdbApiClient>();
        services.AddScoped<TvdbSerieMetadataProvider>();
        services.AddKeyedScoped<ISerieMetadataProvider>("tvdb", (sp, _) => sp.GetRequiredService<TvdbSerieMetadataProvider>());
        services.AddScoped<ISerieLinkedMovieProvider>(sp => sp.GetRequiredService<TvdbSerieMetadataProvider>());
        services.AddScoped<ISearchableMetadataProvider>(sp => sp.GetRequiredService<TvdbSerieMetadataProvider>());
        services.AddScoped<IMetadataProviderInfo>(sp => sp.GetRequiredService<TvdbSerieMetadataProvider>());
        services.AddScoped<IMetadataImageProvider>(sp => sp.GetRequiredService<TvdbSerieMetadataProvider>());
        services.AddScoped<ITvdbPersonLinkProvider, TvdbPersonLinkProvider>();
        services.AddScoped<MusicBrainzMetadataProvider>();
        services.AddScoped<IMetadataProvider<ExternalMusicAlbumMetadata>>(sp => sp.GetRequiredService<MusicBrainzMetadataProvider>());
        services.AddKeyedScoped<IMetadataProvider<ExternalMusicAlbumMetadata>>("musicbrainz", (sp, _) => sp.GetRequiredService<MusicBrainzMetadataProvider>());
        services.AddScoped<IMusicArtistMetadataProvider>(sp => sp.GetRequiredService<MusicBrainzMetadataProvider>());
        services.AddKeyedScoped<IMusicAlbumCandidateProvider>("musicbrainz", (sp, _) => sp.GetRequiredService<MusicBrainzMetadataProvider>());
        services.AddScoped<IMetadataProviderInfo>(sp => sp.GetRequiredService<MusicBrainzMetadataProvider>());
        services.AddScoped<ISearchableMetadataProvider>(sp => sp.GetRequiredService<MusicBrainzMetadataProvider>());
        services.AddScoped<IMetadataImageProvider>(sp => sp.GetRequiredService<MusicBrainzMetadataProvider>());
        services.AddScoped<IMusicArtistMetadataProvider, WikidataMetadataProvider>();
        services.AddHttpClient<ILyricsProvider, LrcLibLyricsProvider>();
        services.AddScoped<IPersonCreditsProvider, TMDbPersonCreditsProvider>();

        services.AddScoped<FederationMetadataProvider>();
        services.AddKeyedScoped<IMetadataProvider<ExternalMovieMetadata>>("federation", (sp, _) => sp.GetRequiredService<FederationMetadataProvider>());
        services.AddKeyedScoped<ISerieMetadataProvider>("federation", (sp, _) => sp.GetRequiredService<FederationMetadataProvider>());
        services.AddKeyedScoped<IMetadataProvider<ExternalMusicAlbumMetadata>>("federation", (sp, _) => sp.GetRequiredService<FederationMetadataProvider>());
        services.AddScoped<IMetadataProviderInfo>(sp => sp.GetRequiredService<FederationMetadataProvider>());

        return services;
    }

    public static void InitializeMediaProcessing(this WebApplication app)
    {
        if (app.Configuration.GetValue<bool>("SmokeTest:SkipFfmpegVerification"))
            return;

        using var scope = app.Services.CreateScope();
        var pathConfiguration = scope.ServiceProvider.GetRequiredService<IOptions<PathsConfiguration>>().Value;

        GlobalFFOptions.Configure(new FFOptions()
        {
            BinaryFolder = pathConfiguration.FFMpegBinaryFolder ?? ""
        });
        VerifyFfmpegExists();
    }

    private static void VerifyFfmpegExists()
    {
        var binaryPath = GlobalFFOptions.GetFFMpegBinaryPath(GlobalFFOptions.Current);
        try
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = binaryPath,
                Arguments = "-version",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            });
            if (process is null)
                throw new InvalidOperationException($"ffmpeg was not found on your system (tried \"{binaryPath}\")");

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            if (!process.WaitForExit(10_000))
            {
                process.Kill(entireProcessTree: true);
                throw new InvalidOperationException($"ffmpeg was not found on your system (tried \"{binaryPath}\")");
            }

            process.WaitForExit();
            if (process.ExitCode != 0)
                throw new InvalidOperationException($"ffmpeg was not found on your system (tried \"{binaryPath}\")");
        }
        catch (Exception ex) when (ex is not InvalidOperationException)
        {
            throw new InvalidOperationException($"ffmpeg was not found on your system (tried \"{binaryPath}\")", ex);
        }
    }
}
