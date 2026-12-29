using AwesomeAssertions;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.Models;
using K7.Clients.Shared.Services;
using K7.Clients.Shared.Enums;
using K7.Server.Domain.Enums;
using K7.Shared;
using K7.Shared.Dtos;
using K7.Shared.Dtos.Entities.Medias;
using K7.Shared.Dtos.Requests;
using K7.Shared.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace K7.Clients.ComponentTests.Services;

[TestFixture]
public class MusicSessionPersistenceTests
{
    [Test]
    public async Task BindAndRestore_ShouldSkip_WhenRememberIsOff()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        store.Read(Arg.Any<string>()).Returns(StoredSnapshot());
        var sut = CreateSut(audio, store, remember: false);

        await sut.BindAndRestoreAsync("user-1");

        audio.Queue.Should().BeEmpty();
        audio.IsVisible.Should().BeFalse();
    }

    [Test]
    public async Task BindAndRestore_ShouldWriteLocal_WhenTheQueueChangesAfterAnEmptyBind()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        var sut = CreateSut(audio, store, remember: true, online: false);
        await sut.BindAndRestoreAsync("user-1");

        await audio.PlayTracksAsync([Track("FromCar")]);

        store.Received().Write(
            Arg.Any<string>(),
            Arg.Is<MusicSessionSnapshotDto>(snapshot =>
                snapshot.Items.Any(item => item.Title == "FromCar")));
    }

    [Test]
    public async Task BindAndRestore_ShouldSkip_WhenQueueIsAlreadyLoaded()
    {
        var audio = CreateAudio();
        await audio.PlayTracksAsync(
        [
            new AudioQueueItem
            {
                IndexedFileId = Guid.NewGuid(),
                MediaId = Guid.NewGuid(),
                Title = "Live",
                Artist = "Artist",
                AlbumTitle = "Album"
            }
        ]);
        var store = Substitute.For<IMusicSessionStore>();
        store.Read(Arg.Any<string>()).Returns(StoredSnapshot());
        var sut = CreateSut(audio, store, remember: true);

        await sut.BindAndRestoreAsync("user-1");

        audio.Queue.Should().ContainSingle();
        audio.CurrentTrack!.Title.Should().Be("Live");
    }

    [Test]
    public async Task BindAndRestore_ShouldDropLocal_WhenSyncedSessionIsGoneFromServer()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        store.Read(Arg.Any<string>()).Returns(StoredSnapshot());
        store.IsSynced(Arg.Any<string>()).Returns(true);
        var deviceId = Guid.NewGuid();
        var api = Substitute.For<IMusicSessionApi>();
        api.GetMusicSessionAsync(deviceId, Arg.Any<CancellationToken>())
            .Returns((MusicSessionSnapshotDto?)null);
        var sut = CreateSut(audio, store, remember: true, api: api, online: true, deviceId: deviceId);

        await sut.BindAndRestoreAsync("user-1");

        audio.IsVisible.Should().BeFalse();
        audio.Queue.Should().BeEmpty();
        store.Received().Delete(Arg.Any<string>());
    }

    [Test]
    public async Task BindAndRestore_ShouldUploadLocal_WhenItNeverReachedTheServer()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        store.Read(Arg.Any<string>()).Returns(StoredSnapshot());
        store.IsSynced(Arg.Any<string>()).Returns(false);
        var deviceId = Guid.NewGuid();
        var api = Substitute.For<IMusicSessionApi>();
        api.GetMusicSessionAsync(deviceId, Arg.Any<CancellationToken>())
            .Returns((MusicSessionSnapshotDto?)null);
        var sut = CreateSut(audio, store, remember: true, api: api, online: true, deviceId: deviceId);

        await sut.BindAndRestoreAsync("user-1");

        audio.CurrentTrack!.Title.Should().Be("Saved");
        audio.IsVisible.Should().BeTrue();
        store.DidNotReceive().Delete(Arg.Any<string>());
        await api.Received().UpsertMusicSessionAsync(
            Arg.Is<UpsertMusicSessionRequest>(request => request.DeviceId == deviceId),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task BindAndRestore_ShouldApplyAccountSettingsToThePlayer_WhenTheSettingsPageWasNeverOpened()
    {
        var audio = CreateAudio();
        var sut = CreateSut(
            audio,
            Substitute.For<IMusicSessionStore>(),
            remember: true,
            settings: new AudioPlayerSettingsDto { CrossfadeDuration = 2, SkipBackSeconds = 25, AdaptiveCrossfade = false });

        await sut.BindAndRestoreAsync("user-1");

        audio.CrossfadeDuration.Should().Be(2);
        audio.SkipBackSeconds.Should().Be(25);
        audio.AdaptiveCrossfade.Should().BeFalse();
    }

    [Test]
    public async Task BindAndRestore_ShouldUseServer_WhenOnline()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        store.Read(Arg.Any<string>()).Returns(StoredSnapshot());
        var deviceId = Guid.NewGuid();
        var remote = StoredSnapshot("Remote");
        var api = Substitute.For<IMusicSessionApi>();
        api.GetMusicSessionAsync(deviceId, Arg.Any<CancellationToken>()).Returns(remote);
        var sut = CreateSut(audio, store, remember: true, api: api, online: true, deviceId: deviceId);

        await sut.BindAndRestoreAsync("user-1");

        audio.CurrentTrack!.Title.Should().Be("Remote");
        audio.IsAwaitingRestoredPlay.Should().BeTrue();
        store.DidNotReceive().Delete(Arg.Any<string>());
    }

    [Test]
    public async Task BindAndRestore_ShouldUseLocal_WhenOffline()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        store.Read(Arg.Any<string>()).Returns(StoredSnapshot());
        var sut = CreateSut(audio, store, remember: true, online: false);

        await sut.BindAndRestoreAsync("user-1");

        audio.CurrentTrack!.Title.Should().Be("Saved");
        audio.IsVisible.Should().BeTrue();
    }

    [Test]
    public async Task FinishedQueue_ShouldDropTheSavedSession_AndKeepThePlayer()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        var deviceId = Guid.NewGuid();
        var api = Substitute.For<IMusicSessionApi>();
        var sut = CreateSut(audio, store, remember: true, api: api, online: true, deviceId: deviceId);
        await sut.BindAndRestoreAsync("user-1");
        await audio.PlayTracksAsync(
        [
            new AudioQueueItem
            {
                IndexedFileId = Guid.NewGuid(),
                MediaId = Guid.NewGuid(),
                Title = "Last",
                Artist = "Artist",
                AlbumTitle = "Album"
            }
        ]);

        await audio.NextAsync();

        audio.IsQueueExhausted.Should().BeTrue();
        audio.Queue.Should().ContainSingle();
        audio.IsVisible.Should().BeTrue();
        store.Received().Delete(Arg.Any<string>());
        await api.Received().DeleteMusicSessionAsync(deviceId, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task StoppedPlayer_ShouldDropTheSavedSession_WhenTheQueueIsCleared()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        var deviceId = Guid.NewGuid();
        var api = Substitute.For<IMusicSessionApi>();
        var sut = CreateSut(audio, store, remember: true, api: api, online: true, deviceId: deviceId);
        await sut.BindAndRestoreAsync("user-1");
        await audio.PlayTracksAsync([Track("Stopped")]);
        store.ClearReceivedCalls();

        audio.ClearQueue();
        audio.Stop();
        await audio.HideAsync();

        store.Received().Delete(Arg.Any<string>());
        store.DidNotReceive().Write(Arg.Any<string>(), Arg.Any<MusicSessionSnapshotDto>());
        await api.Received().DeleteMusicSessionAsync(deviceId, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task StoppedPlayer_ShouldStayEmpty_WhenTheRestoredQueueIsStillLoading()
    {
        var audio = CreateAudio();
        var store = new MemoryMusicSessionStore();
        var album = Guid.NewGuid();
        var saved = StoredSnapshot() with { SourceKind = MusicSessionSourceKind.Album, SourceId = album };
        store.Write("user-1.none", saved);
        var loading = new TaskCompletionSource<MediaDto?>();
        var media = Substitute.For<IMediaService>();
        media.GetMediaAsync(album, Arg.Any<CancellationToken>(), Arg.Any<bool>()).Returns(loading.Task);
        var sut = CreateSut(audio, store, remember: true, online: false, media: media);
        await sut.BindAndRestoreAsync("user-1");
        audio.Queue.Should().ContainSingle();

        audio.ClearQueue();
        audio.Stop();
        await audio.HideAsync();
        loading.SetResult(AlbumWith(album, saved.CurrentMediaId!.Value));

        audio.Queue.Should().BeEmpty();
        store.Read("user-1.none").Should().BeNull();
    }

    [Test]
    public async Task StoppedPlayer_ShouldNotComeBack_WhenTheServerWasUnreachableDuringTheStop()
    {
        var store = new MemoryMusicSessionStore();
        var deviceId = Guid.NewGuid();
        var api = Substitute.For<IMusicSessionApi>();
        var audio = CreateAudio();
        var sut = CreateSut(audio, store, remember: true, api: api, online: true, deviceId: deviceId);
        await sut.BindAndRestoreAsync("user-1");
        await audio.PlayTracksAsync([Track("Stopped")]);
        api.DeleteMusicSessionAsync(deviceId, Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new HttpRequestException()));
        audio.ClearQueue();
        audio.Stop();

        var restartedApi = Substitute.For<IMusicSessionApi>();
        restartedApi.GetMusicSessionAsync(deviceId, Arg.Any<CancellationToken>()).Returns(StoredSnapshot());
        var restartedAudio = CreateAudio();
        var restarted = CreateSut(restartedAudio, store, remember: true, api: restartedApi, online: true, deviceId: deviceId);
        await restarted.BindAndRestoreAsync("user-1");

        restartedAudio.Queue.Should().BeEmpty();
        await restartedApi.Received(1).DeleteMusicSessionAsync(deviceId, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task StoppedPlayer_ShouldDeleteAfterTheRunningUpload()
    {
        var store = new MemoryMusicSessionStore();
        var deviceId = Guid.NewGuid();
        var upload = new TaskCompletionSource();
        var calls = new List<string>();
        var api = Substitute.For<IMusicSessionApi>();
        api.UpsertMusicSessionAsync(Arg.Any<UpsertMusicSessionRequest>(), Arg.Any<CancellationToken>())
            .Returns(async _ =>
            {
                await upload.Task;
                calls.Add("upload");
            });
        api.DeleteMusicSessionAsync(deviceId, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                calls.Add("delete");
                return Task.CompletedTask;
            });
        var audio = CreateAudio();
        var sut = CreateSut(audio, store, remember: true, api: api, online: true, deviceId: deviceId);
        await sut.BindAndRestoreAsync("user-1");
        await audio.PlayTracksAsync([Track("Stopped")]);
        sut.Flush();

        audio.ClearQueue();
        audio.Stop();
        upload.SetResult();

        await WaitUntilAsync(() => calls.Count >= 2);
        calls.Should().Equal("upload", "delete");
        store.Read("user-1.none").Should().BeNull();
    }

    [Test]
    public async Task RepeatAll_ShouldKeepTheSavedSession_WhenTheQueueWraps()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        var deviceId = Guid.NewGuid();
        var api = Substitute.For<IMusicSessionApi>();
        var sut = CreateSut(audio, store, remember: true, api: api, online: true, deviceId: deviceId);
        await sut.BindAndRestoreAsync("user-1");
        await audio.PlayTracksAsync(
        [
            Track("One"),
            Track("Two")
        ], startIndex: 1);
        audio.SetRepeat(RepeatMode.All);

        await audio.NextAsync();

        audio.IsQueueExhausted.Should().BeFalse();
        audio.CurrentTrack!.Title.Should().Be("One");
        store.DidNotReceive().Delete(Arg.Any<string>());
    }

    [Test]
    public async Task FinishedQueue_ShouldSaveAgain_WhenPlaybackRestarts()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        var deviceId = Guid.NewGuid();
        var api = Substitute.For<IMusicSessionApi>();
        var sut = CreateSut(audio, store, remember: true, api: api, online: true, deviceId: deviceId);
        await sut.BindAndRestoreAsync("user-1");
        await audio.PlayTracksAsync([Track("Last")]);
        await audio.NextAsync();
        api.ClearReceivedCalls();

        audio.Play();
        audio.PlaybackState = PlaybackState.Playing;
        await Task.Delay(700);

        audio.IsQueueExhausted.Should().BeFalse();
        audio.IsVisible.Should().BeTrue();
        await api.Received().UpsertMusicSessionAsync(
            Arg.Is<UpsertMusicSessionRequest>(request => request.DeviceId == deviceId),
            Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task EndedPlayback_ShouldKeepTheSavedSession_WhenTheQueueIsNotExhausted()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        var deviceId = Guid.NewGuid();
        var api = Substitute.For<IMusicSessionApi>();
        var sut = CreateSut(audio, store, remember: true, api: api, online: true, deviceId: deviceId);
        await sut.BindAndRestoreAsync("user-1");
        await audio.PlayTracksAsync([Track("Now")]);

        audio.PlaybackState = PlaybackState.Ended;

        audio.IsQueueExhausted.Should().BeFalse();
        store.DidNotReceive().Delete(Arg.Any<string>());
        await api.DidNotReceive().DeleteMusicSessionAsync(deviceId, Arg.Any<CancellationToken>());
    }

    [Test]
    public async Task BindAndRestore_ShouldKeepLocal_WhenTheServerCannotBeReached()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        store.Read(Arg.Any<string>()).Returns(StoredSnapshot());
        var deviceId = Guid.NewGuid();
        var api = Substitute.For<IMusicSessionApi>();
        api.GetMusicSessionAsync(deviceId, Arg.Any<CancellationToken>())
            .Returns<Task<MusicSessionSnapshotDto?>>(_ => throw new HttpRequestException("offline"));
        var sut = CreateSut(audio, store, remember: true, api: api, online: true, deviceId: deviceId);

        await sut.BindAndRestoreAsync("user-1");

        audio.CurrentTrack!.Title.Should().Be("Saved");
        store.DidNotReceive().Delete(Arg.Any<string>());
    }

    [Test]
    public async Task BindAndRestore_ShouldDropThePreviousUserQueue_WhenAnotherUserSignsIn()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        store.Read("user-2.none").Returns(StoredSnapshot("Second"));
        var sut = CreateSut(audio, store, remember: true, online: false);
        await sut.BindAndRestoreAsync("user-1");
        await audio.PlayTracksAsync([Track("First")]);

        await sut.BindAndRestoreAsync("user-2");

        audio.Queue.Should().ContainSingle();
        audio.CurrentTrack!.Title.Should().Be("Second");
        audio.IsAwaitingRestoredPlay.Should().BeTrue();
        store.DidNotReceive().Delete(Arg.Any<string>());
    }

    [Test]
    public async Task BindAndRestore_ShouldDropThePreviousQueue_WhenTheNewUserHasNoSession()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        var sut = CreateSut(audio, store, remember: true, online: false);
        await sut.BindAndRestoreAsync("user-1");
        await audio.PlayTracksAsync([Track("First")]);

        await sut.BindAndRestoreAsync("user-2");

        audio.Queue.Should().BeEmpty();
        audio.IsVisible.Should().BeFalse();
        store.DidNotReceive().Write(
            Arg.Is<string>(key => key.StartsWith("user-2")),
            Arg.Any<MusicSessionSnapshotDto>());
    }

    [Test]
    public async Task BindAndRestore_ShouldIgnoreAStaleRestore_WhenAnotherUserBindsDuringTheFetch()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        var deviceId = Guid.NewGuid();
        var api = Substitute.For<IMusicSessionApi>();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new TaskCompletionSource<MusicSessionSnapshotDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        api.GetMusicSessionAsync(deviceId, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                var call = Interlocked.Increment(ref calls);
                if (call == 1)
                {
                    started.TrySetResult();
                    return first.Task;
                }

                return Task.FromResult<MusicSessionSnapshotDto?>(StoredSnapshot("Second"));
            });
        var sut = CreateSut(audio, store, remember: true, api: api, online: true, deviceId: deviceId);

        var firstBind = sut.BindAndRestoreAsync("user-1");
        await started.Task;
        var secondBind = sut.BindAndRestoreAsync("user-2");
        first.SetResult(StoredSnapshot("First"));
        await Task.WhenAll(firstBind, secondBind);

        audio.CurrentTrack!.Title.Should().Be("Second");
    }

    [Test]
    public async Task BindAndRestore_ShouldLoadTheProfileSession_WhenTheSharedProfileChanges()
    {
        var audio = CreateAudio();
        var store = Substitute.For<IMusicSessionStore>();
        var profileId = Guid.NewGuid();
        var profiles = Substitute.For<ISharedProfileSessionService>();
        profiles.ActiveGroupId.Returns((Guid?)null);
        store.Read($"user-1.{profileId:D}").Returns(StoredSnapshot("Profile"));
        var sut = CreateSut(audio, store, remember: true, online: false, profiles: profiles);
        await sut.BindAndRestoreAsync("user-1");
        await audio.PlayTracksAsync([Track("Personal")]);

        profiles.ActiveGroupId.Returns(profileId);
        profiles.ActiveGroupChanged += Raise.Event<Action>();
        await WaitUntilAsync(() => audio.CurrentTrack?.Title == "Profile");

        audio.Queue.Should().ContainSingle();
        audio.CurrentTrack!.Title.Should().Be("Profile");
        store.DidNotReceive().Write(
            Arg.Is<string>(key => key.Contains(profileId.ToString("D"))),
            Arg.Is<MusicSessionSnapshotDto>(snapshot => snapshot.Items.Any(item => item.Title == "Personal")));
    }

    [Test]
    public async Task BindAndRestore_ShouldShowTheSignedInUsersRating_WhenTheSnapshotHasAnotherRating()
    {
        var audio = CreateAudio();
        var saved = StoredSnapshot("Saved");
        var mediaId = saved.Items[0].MediaId;
        var rated = saved with
        {
            Items = [saved.Items[0] with { UserRating = 9 }]
        };
        var store = Substitute.For<IMusicSessionStore>();
        store.Read(Arg.Any<string>()).Returns(rated);
        var deviceId = Guid.NewGuid();
        var api = Substitute.For<IMusicSessionApi>();
        api.GetMusicSessionAsync(deviceId, Arg.Any<CancellationToken>())
            .Returns((MusicSessionSnapshotDto?)null);
        var media = Substitute.For<IMediaService>();
        media.GetLiteMediasAsync(Arg.Any<GetMediasWithPaginationQuery>(), Arg.Any<CancellationToken>())
            .Returns(new PaginatedListDto<LiteMediaDto>
            {
                Items = [new LiteMusicTrackDto { Id = mediaId, UserRating = null }]
            });
        var sut = CreateSut(
            audio,
            store,
            remember: true,
            api: api,
            online: true,
            deviceId: deviceId,
            media: media);

        await sut.BindAndRestoreAsync("user-1");

        audio.CurrentTrack!.Title.Should().Be("Saved");
        audio.CurrentTrack.UserRating.Should().BeNull();
        await WaitUntilAsync(() => media.ReceivedCalls().Any());
        audio.CurrentTrack.UserRating.Should().BeNull();
    }

    private static AudioPlayerService CreateAudio()
    {
        var streamUri = Substitute.For<IStreamUriService>();
        var storage = Substitute.For<IDeviceStorageService>();
        storage.Get(Arg.Any<PreferenceKey<bool>>(), Arg.Any<bool>())
            .Returns(ci => ci.ArgAt<bool>(1));
        storage.Get(Arg.Any<PreferenceKey<double>>(), Arg.Any<double>())
            .Returns(ci => ci.ArgAt<double>(1));
        storage.Get(Arg.Any<PreferenceKey<string?>>(), Arg.Any<string?>())
            .Returns(ci => ci.ArgAt<string?>(1));
        return new AudioPlayerService(streamUri, storage);
    }

    private static MusicAlbumDto AlbumWith(Guid albumId, params Guid[] trackIds) =>
        new()
        {
            Id = albumId,
            Tracks = trackIds
                .Select(id => new LiteMusicTrackDto { Id = id, IndexedFileId = Guid.NewGuid(), Title = "Album track" })
                .ToList()
        };

    private static AudioQueueItem Track(string title) =>
        new()
        {
            IndexedFileId = Guid.NewGuid(),
            MediaId = Guid.NewGuid(),
            Title = title,
            Artist = "Artist",
            AlbumTitle = "Album"
        };

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(2);
        while (!condition() && DateTime.UtcNow < deadline)
            await Task.Delay(10);

        condition().Should().BeTrue();
    }

    private static MusicSessionPersistenceService CreateSut(
        AudioPlayerService audio,
        IMusicSessionStore store,
        bool remember,
        IMusicSessionApi? api = null,
        bool online = false,
        Guid? deviceId = null,
        ISharedProfileSessionService? profiles = null,
        IMediaService? media = null,
        AudioPlayerSettingsDto? settings = null)
    {
        var preferences = Substitute.For<IUserPreferencesService>();
        preferences.GetEffectiveAudioPlayerSettingsAsync(Arg.Any<CancellationToken>())
            .Returns((settings ?? new AudioPlayerSettingsDto()) with { RememberMusicSession = remember });

        var syncPlay = Substitute.For<ISyncPlayService>();
        syncPlay.IsInGroup.Returns(false);

        profiles ??= Substitute.For<ISharedProfileSessionService>();
        profiles.ActiveGroupId.Returns((Guid?)null);

        var connectivity = Substitute.For<IConnectivityService>();
        connectivity.IsOnline.Returns(online);

        var storage = Substitute.For<IDeviceStorageService>();
        if (deviceId is Guid id)
            storage.Get(PreferenceKeys.DEVICE_ID).Returns(id.ToString());

        return new MusicSessionPersistenceService(
            audio,
            Substitute.For<IMusicRadioPlaybackService>(),
            store,
            api ?? Substitute.For<IMusicSessionApi>(),
            storage,
            preferences,
            media ?? Substitute.For<IMediaService>(),
            Substitute.For<IPlaylistService>(),
            Substitute.For<IK7ServerService>(),
            syncPlay,
            profiles,
            connectivity,
            Substitute.For<IUserRatingSync>(),
            new AudioPlayerSettingsApplier(
                audio,
                new AutoplayService(
                    audio,
                    Substitute.For<IMusicRadioPlaybackService>(),
                    storage,
                    Substitute.For<IServerPreferencesService>()),
                storage),
            NullLogger<MusicSessionPersistenceService>.Instance);
    }

    private static MusicSessionSnapshotDto StoredSnapshot(string title = "Saved") =>
        new()
        {
            CurrentMediaId = Guid.NewGuid(),
            Items =
            [
                new MusicSessionTrackDto
                {
                    IndexedFileId = Guid.NewGuid(),
                    MediaId = Guid.NewGuid(),
                    Title = title
                }
            ]
        };
}
