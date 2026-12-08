using System.Threading.Channels;
using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.MediaRequests.Services;
using K7.Server.Application.Services;
using K7.Server.Application.UnitTests.Features.Discovery;
using K7.Server.Domain.Entities.Discovery;
using K7.Server.Domain.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace K7.Server.Application.UnitTests.Features.MediaRequests;

/// <summary>
/// The loop that hands the accepted requests over. Nothing here waits for the clock: a test
/// goes on when the loop asks for its next submitter, reads the setup or logs.
/// </summary>
[TestFixture]
public class MediaRequestSubmissionServiceTests
{
    private const string Artist = "056e4f3e-d505-4dad-8ec1-d04f521cbb56";
    private const string Discovery = "00054665-89fb-3cdb-8f1c-f8d1c3f7a5a1";

    // Only there so a broken loop fails the test instead of hanging the run.
    private static readonly TimeSpan _guard = TimeSpan.FromSeconds(30);

    private DiscoveryTestBed _bed = null!;
    private ISetupService _setup = null!;
    private MediaRequestSubmissionSignal _signal = null!;
    private Channel<int> _iterations = null!;
    private RecordingLogger _logger = null!;
    private ServiceProvider _provider = null!;
    private Func<MediaRequestSubmitter> _newSubmitter = null!;
    private int _iterationCount;

    [SetUp]
    public void SetUp()
    {
        _bed = new DiscoveryTestBed();
        _setup = Substitute.For<ISetupService>();
        _setup.IsSetupCompletedAsync(Arg.Any<CancellationToken>()).Returns(true);
        _signal = new MediaRequestSubmissionSignal();
        _iterations = Channel.CreateUnbounded<int>();
        _logger = new RecordingLogger();
        _iterationCount = 0;
        _newSubmitter = NewSubmitter;

        var services = new ServiceCollection();
        services.AddSingleton(_setup);

        // The loop asks for a submitter once per iteration: that is how a test counts them.
        services.AddTransient(_ =>
        {
            var iteration = Interlocked.Increment(ref _iterationCount);
            _iterations.Writer.TryWrite(iteration);
            return _newSubmitter();
        });
        _provider = services.BuildServiceProvider();
    }

    [TearDown]
    public void TearDown()
    {
        _provider.Dispose();
        _bed.Dispose();
    }

    private MediaRequestSubmissionService NewService() =>
        new(_provider.GetRequiredService<IServiceScopeFactory>(), _signal, _logger);

    private MediaRequestSubmitter NewSubmitter() =>
        new(
            _bed.Context,
            _bed.Processor,
            new MediaRequestEventPublisher(
                _bed.Context,
                Substitute.For<IDomainEventPublisher>(),
                _bed.Time,
                NullLogger<MediaRequestEventPublisher>.Instance),
            _bed.Time,
            NullLogger<MediaRequestSubmitter>.Instance);

    private async Task<MediaRequest> AddWaitingAlbumAsync()
    {
        var fulfiller = Substitute.For<IMediaRequestFulfiller>();
        fulfiller.Name.Returns("lidarr");
        fulfiller.Supports(MediaType.MusicAlbum).Returns(true);
        fulfiller.SubmitAsync(Arg.Any<FulfillmentTarget>(), Arg.Any<CancellationToken>()).Returns("77");
        _bed.Fulfillers.Add(fulfiller);

        var parent = _bed.AddRequest(MediaType.MusicArtist, Artist, MediaRequestStatus.Approved);
        var album = _bed.AddRequest(MediaType.MusicAlbum, Discovery, MediaRequestStatus.Approved);
        album.ParentRequestId = parent.Id;
        album.ArtistExternalId = Artist;
        album.DecidedAt = _bed.Time.GetUtcNow();
        await _bed.SaveAsync();
        return album;
    }

    private async Task<int> NextIterationAsync() =>
        await _iterations.Reader.ReadAsync().AsTask().WaitAsync(_guard);

    [Test]
    public async Task ExecuteAsync_ShouldHandOverAtStart_AndAgainAsSoonAsItIsSignalled()
    {
        var album = await AddWaitingAlbumAsync();
        using var service = NewService();

        await service.StartAsync(CancellationToken.None);
        var first = await NextIterationAsync();
        _signal.Notify();
        var second = await NextIterationAsync();
        await service.StopAsync(CancellationToken.None).WaitAsync(_guard);

        // The second iteration only starts once the first one is over.
        first.Should().Be(1);
        second.Should().Be(2);
        album.FulfillerReference.Should().Be("77");
        _logger.Errors.Should().BeEmpty();
    }

    [Test]
    public async Task ExecuteAsync_ShouldLogAndStayAlive_WhenAnIterationThrows()
    {
        _newSubmitter = () => throw new InvalidOperationException("database is down");
        using var service = NewService();

        await service.StartAsync(CancellationToken.None);
        var error = await _logger.FirstError.WaitAsync(_guard);

        error.Should().BeOfType<InvalidOperationException>().Which.Message.Should().Be("database is down");
        service.ExecuteTask.Should().NotBeNull();
        service.ExecuteTask!.IsFaulted.Should().BeFalse("the failure of one iteration is caught, the loop waits before the next one");

        await service.StopAsync(CancellationToken.None).WaitAsync(_guard);

        service.ExecuteTask.IsCompletedSuccessfully.Should().BeTrue("the loop was still there to hear the stop");
        _iterationCount.Should().Be(1);
    }

    [Test]
    public async Task ExecuteAsync_ShouldStopWithoutAnError_WhenTheServerStopsWhileItWaits()
    {
        using var service = NewService();

        await service.StartAsync(CancellationToken.None);
        await NextIterationAsync();
        await service.StopAsync(CancellationToken.None).WaitAsync(_guard);

        service.ExecuteTask!.IsCompletedSuccessfully.Should().BeTrue();
        _logger.Errors.Should().BeEmpty();
    }

    [Test]
    public async Task ExecuteAsync_ShouldHandNothingOver_WhileTheServerIsNotSetUp()
    {
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _setup.IsSetupCompletedAsync(Arg.Any<CancellationToken>()).Returns(_ =>
        {
            asked.TrySetResult();
            return false;
        });
        using var service = NewService();

        await service.StartAsync(CancellationToken.None);
        await asked.Task.WaitAsync(_guard);
        await service.StopAsync(CancellationToken.None).WaitAsync(_guard);

        _iterationCount.Should().Be(0);
    }

    private sealed class RecordingLogger : ILogger<MediaRequestSubmissionService>
    {
        private readonly TaskCompletionSource<Exception?> _firstError = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly List<Exception?> _errors = [];

        public Task<Exception?> FirstError => _firstError.Task;

        public IReadOnlyList<Exception?> Errors
        {
            get
            {
                lock (_errors)
                    return [.. _errors];
            }
        }

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel < LogLevel.Error)
                return;

            lock (_errors)
                _errors.Add(exception);

            _firstError.TrySetResult(exception);
        }
    }
}
