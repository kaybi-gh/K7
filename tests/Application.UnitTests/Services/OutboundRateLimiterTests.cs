using K7.Server.Application.Services;
using K7.Server.Application.UnitTests.Features.Discovery;

namespace K7.Server.Application.UnitTests.Services;

[TestFixture]
public class OutboundRateLimiterTests
{
    private const string Host = "slow.example";

    [Test]
    public async Task WaitAsync_ShouldLetACallSomebodyWaitsForGoBeforeTheBackgroundOnesThatQueuedFirst()
    {
        var limiter = new OutboundRateLimiter();
        limiter.ConfigureHost(Host, TimeSpan.FromMilliseconds(150));
        await limiter.WaitAsync(Host);

        var order = new List<string>();
        async Task Call(string name, bool interactive)
        {
            await limiter.WaitAsync(Host, interactive);
            lock (order)
                order.Add(name);
        }

        var background = Enumerable.Range(1, 3).Select(i => Call($"background {i}", false)).ToList();
        await Task.Delay(30);
        var page = Call("page", true);
        await Task.WhenAll(background.Append(page));

        order.IndexOf("page").Should().BeLessThanOrEqualTo(1, "at most the call already about to leave goes before it");
    }

    [Test]
    public async Task WaitAsync_ShouldNotHoldTheBackgroundCalls_WhenTheCallSomebodyWaitedForIsCancelled()
    {
        var limiter = new OutboundRateLimiter();
        limiter.ConfigureHost(Host, TimeSpan.FromMilliseconds(300));
        await limiter.WaitAsync(Host);
        using var leaving = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));

        var first = limiter.WaitAsync(Host);
        var page = async () => await limiter.WaitAsync(Host, interactive: true, leaving.Token);
        await page.Should().ThrowAsync<OperationCanceledException>();
        await first;

        var later = limiter.WaitAsync(Host);
        (await Task.WhenAny(later, Task.Delay(TimeSpan.FromSeconds(5)))).Should().Be(later);
    }

    [Test]
    public async Task WaitAsync_ShouldNotWait_ForAHostNobodyConfigured()
    {
        var limiter = new OutboundRateLimiter();

        var wait = limiter.WaitAsync("unknown.example", interactive: true);

        wait.IsCompleted.Should().BeTrue();
        await wait;
    }

    [Test]
    public async Task WaitAsync_ShouldNotLetBackgroundWorkGoFirst_EvenWhenItsCallsSayAPageIsWaiting()
    {
        var limiter = new OutboundRateLimiter();
        limiter.ConfigureHost(Host, TimeSpan.FromMilliseconds(150));
        await limiter.WaitAsync(Host);

        var order = new List<string>();
        async Task Call(string name, bool background)
        {
            using var scope = background ? OutboundRateLimiter.BeginBackground() : null;
            await limiter.WaitAsync(Host, interactive: true);
            lock (order)
                order.Add(name);
        }

        var ahead = Enumerable.Range(1, 3).Select(i => Call($"read ahead {i}", background: true)).ToList();
        await Task.Delay(30);
        var page = Call("page", background: false);
        await Task.WhenAll(ahead.Append(page));

        order.IndexOf("page").Should().BeLessThanOrEqualTo(1, "at most the call already about to leave goes before it");
    }

    [Test]
    public async Task BeginBackground_ShouldEndWithItsScope_AndNotReachTheCaller()
    {
        var limiter = new OutboundRateLimiter();
        limiter.ConfigureHost(Host, TimeSpan.FromMilliseconds(100));
        await limiter.WaitAsync(Host);

        async Task ReadAheadAsync()
        {
            using var scope = OutboundRateLimiter.BeginBackground();
            await Task.Yield();
        }

        await ReadAheadAsync();
        var order = new List<string>();
        async Task Call(string name, bool interactive)
        {
            await limiter.WaitAsync(Host, interactive);
            lock (order)
                order.Add(name);
        }

        var queued = Enumerable.Range(1, 3).Select(i => Call($"queued {i}", false)).ToList();
        await Task.Delay(30);
        var page = Call("page", true);
        await Task.WhenAll(queued.Append(page));

        order.IndexOf("page").Should().BeLessThanOrEqualTo(1);
    }

    [Test]
    public async Task WaitAsync_ShouldSpaceTheCallsToAHost_OnTheClockItWasGiven()
    {
        var time = new TestTimeProvider(new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero));
        var limiter = new OutboundRateLimiter(time);
        limiter.ConfigureHost(Host, TimeSpan.FromMinutes(10));
        await limiter.WaitAsync(Host);

        time.Advance(TimeSpan.FromMinutes(10));
        var second = limiter.WaitAsync(Host);

        (await Task.WhenAny(second, Task.Delay(TimeSpan.FromSeconds(5)))).Should().Be(second, "ten minutes went by on that clock");
    }
}
