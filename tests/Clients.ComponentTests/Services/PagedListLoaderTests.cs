using K7.Clients.Shared.Services;
using K7.Shared.Dtos;

namespace K7.Clients.ComponentTests.Services;

[TestFixture]
public class PagedListLoaderTests
{
    [Test]
    public async Task GetRange_ShouldAskTheServerOnce_WhenItSentTheWholeListUnpaged()
    {
        var calls = 0;
        var all = Enumerable.Range(0, 130).Select(i => $"item-{i:000}").ToList();
        var loader = new PagedListLoader<string>(
            (_, _) =>
            {
                calls++;
                return Task.FromResult<PaginatedListDto<string>?>(new() { Items = all, TotalCount = all.Count });
            },
            item => item,
            items => Task.FromResult<IReadOnlyList<string>>([.. items.Where(i => i.EndsWith('0')).OrderDescending()]));

        var range = await loader.GetRangeAsync(0, 2);

        range.Should().Equal("item-120", "item-110");
        loader.TotalCount.Should().Be(13);
        loader.IndexOf("item-000").Should().Be(12);
        loader.Find("item-050").Should().Be("item-050");
        loader.Find("item-051").Should().BeNull();
        calls.Should().Be(1);
    }

    [Test]
    public async Task GetRange_ShouldNotFilterAgain_WhenTheServerDid()
    {
        var loader = new PagedListLoader<string>(
            (_, _) => Task.FromResult<PaginatedListDto<string>?>(new() { Items = ["a"], TotalCount = 1, FilteredByServer = true }),
            item => item,
            _ => throw new InvalidOperationException());

        (await loader.GetRangeAsync(0, 10)).Should().Equal("a");
        (await loader.GetAllAsync()).Should().Equal("a");
    }

    [TestCase(0, 20, "1")]
    [TestCase(0, 30, "1,2")]
    [TestCase(40, 30, "1,2")]
    [TestCase(40, 40, "1,2,3")]
    [TestCase(90, 40, "1,2,3")]
    public async Task GetRange_ShouldAskForTheNextPage_WhenItComesNearIt(int start, int count, string expected)
    {
        var pages = new List<int>();
        var loader = new PagedListLoader<string>(
            (number, size) =>
            {
                pages.Add(number);
                return Task.FromResult<PaginatedListDto<string>?>(new PaginatedListDto<string>
                {
                    Items = [.. Enumerable.Range((number - 1) * size, Math.Min(size, 130 - (number - 1) * size)).Select(i => $"{i}")],
                    TotalCount = 130,
                    FilteredByServer = true
                });
            },
            item => item);

        await loader.GetRangeAsync(start, count);

        string.Join(',', pages).Should().Be(expected);
    }
}
