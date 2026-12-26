using System.Reflection;
using K7.Clients.Shared.Interfaces;
using K7.Clients.Shared.UI.Helpers;
using K7.Shared.Dtos.Entities;
using K7.Shared.Interfaces;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class ListFilterKeysTests
{
    private readonly IPageFilterStorage _storage = Substitute.For<IPageFilterStorage>();
    private readonly ILibraryService _libraries = Substitute.For<ILibraryService>();

    [SetUp]
    public void SetUp()
    {
        _storage.ClearReceivedCalls();
        _libraries.ClearReceivedCalls();
    }

    [Test]
    public void All_ShouldHoldTheKeyOfEveryPage_WhenAPageRemembersItsFilters()
    {
        var keys = typeof(ListFilterKeys).Assembly.GetTypes()
            .Select(type => type.GetField("FilterStorageKey", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            .OfType<FieldInfo>()
            .Where(field => field.IsLiteral)
            .Select(field => (string)field.GetRawConstantValue()!)
            .ToList();

        keys.Should().HaveCountGreaterThan(5).And.BeSubsetOf(ListFilterKeys.All);
    }

    [Test]
    public async Task ClearAll_ShouldForgetEveryPageAndLibraryGroup()
    {
        var group = new LibraryGroupDto { Id = Guid.NewGuid(), Title = "Films", MediaType = default };
        _libraries.GetLibraryGroupsAsync(Arg.Any<CancellationToken>()).Returns(new List<LibraryGroupDto> { group });

        await ListFilterKeys.ClearAllAsync(_storage, _libraries);

        Cleared().Should().BeEquivalentTo([.. ListFilterKeys.All, $"library-group.{group.Id}"]);
    }

    [Test]
    public async Task ClearAll_ShouldStillForgetThePages_WhenTheServerIsOutOfReach()
    {
        _libraries.GetLibraryGroupsAsync(Arg.Any<CancellationToken>())
            .Returns<List<LibraryGroupDto>>(_ => throw new HttpRequestException());

        await ListFilterKeys.ClearAllAsync(_storage, _libraries);

        Cleared().Should().BeEquivalentTo(ListFilterKeys.All);
    }

    private List<string> Cleared() =>
        [.. _storage.ReceivedCalls().Select(call => (string)call.GetArguments()[0]!)];
}
