using K7.Clients.Shared.UI.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public class CardRowsTests
{
    [TestCase(0, "")]
    [TestCase(1, "1")]
    [TestCase(2, "22")]
    [TestCase(3, "333")]
    [TestCase(4, "2222")]
    [TestCase(5, "33322")]
    [TestCase(7, "3332222")]
    [TestCase(8, "33333322")]
    [TestCase(9, "333333333")]
    [TestCase(10, "3333332222")]
    public void Lines_ShouldFillEveryRow_WhateverTheCount(int count, string expected) =>
        string.Concat(CardRows.Lines(count)).Should().Be(expected);

    [TestCase(5, "22333")]
    [TestCase(8, "22333333")]
    public void Covers_ShouldPutTheWidestFirst(int count, string expected) =>
        string.Concat(CardRows.Covers(count)).Should().Be(expected);

    [TestCase(6, 1, "3")]
    [TestCase(4, 1, "2")]
    [TestCase(5, 4, "3333")]
    [TestCase(0, 4, "2222")]
    public void LinesUnder_ShouldTakeTheWidthOfTheCardsAbove(int covers, int count, string expected) =>
        string.Concat(CardRows.LinesUnder(covers, count)).Should().Be(expected);
}
