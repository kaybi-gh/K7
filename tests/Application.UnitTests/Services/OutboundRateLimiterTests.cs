using K7.Server.Application.Services;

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
}
