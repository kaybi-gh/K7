using K7.Server.Application.Common.Interfaces;
using K7.Server.Application.Features.Discovery.Services;

namespace K7.Server.Application.UnitTests.Features.Discovery;

[TestFixture]
public class MusicPreviewMatcherTests
{
    private static ExternalTrack Track(int position, string title) => new(position, title, null);

    private static MusicPreviewTrack Preview(int position, string title, int disc = 1) =>
        new(disc, position, title, $"https://preview/{disc}-{position}.mp3");

    [TestCase("Beyoncé", "beyonce")]
    [TestCase("Guns N' Roses", "gunsnroses")]
    [TestCase("  Sigur Rós ", "sigurros")]
    [TestCase("( )", "")]
    [TestCase(null, "")]
    public void Normalize_ShouldKeepLettersAndDigitsWithoutAccentsOrCase(string? value, string expected) =>
        MusicPreviewMatcher.Normalize(value).Should().Be(expected);

    [Test]
    public void Match_ShouldGiveEachTrackThePreviewOfTheSameTitle_WhateverTheOrder()
    {
        var matched = MusicPreviewMatcher.Match(
            [Track(1, "One More Time"), Track(2, "Aerodynamic"), Track(3, "Digital Love")],
            [Preview(1, "Aerodynamic"), Preview(2, "ONE MORE TIME"), Preview(3, "Something Else")]);

        matched.Should().BeEquivalentTo(new Dictionary<int, string>
        {
            [1] = "https://preview/1-2.mp3",
            [2] = "https://preview/1-1.mp3"
        });
    }

    [Test]
    public void Match_ShouldTakeThePreviewAtTheSamePlace_WhenOneTitleHoldsTheOther()
    {
        var matched = MusicPreviewMatcher.Match(
            [Track(1, "Come Together"), Track(2, "Something")],
            [Preview(1, "Come Together - Remastered 2009"), Preview(2, "Something (Remastered 2009)")]);

        matched.Keys.Should().BeEquivalentTo([1, 2]);
    }

    [Test]
    public void Match_ShouldLeaveATrackWithoutPreview_RatherThanGiveItAnotherOne()
    {
        // Another edition: a track was added in second place, everything after it moved.
        var matched = MusicPreviewMatcher.Match(
            [Track(1, "Intro"), Track(2, "Hidden Track"), Track(3, "Finale")],
            [Preview(1, "Intro"), Preview(2, "Finale")]);

        matched.Should().BeEquivalentTo(new Dictionary<int, string>
        {
            [1] = "https://preview/1-1.mp3",
            [3] = "https://preview/1-2.mp3"
        });
    }

    [Test]
    public void Match_ShouldGiveAPreviewToOneTrackOnly_AndFollowTheDiscs()
    {
        var matched = MusicPreviewMatcher.Match(
            [Track(1, "Intro"), Track(2, "Song"), Track(3, "Intro")],
            [Preview(1, "Intro", disc: 2), Preview(1, "Intro"), Preview(2, "Song")]);

        matched[1].Should().Be("https://preview/1-1.mp3");
        matched[3].Should().Be("https://preview/2-1.mp3");
    }

    [Test]
    public void Match_ShouldGiveNothing_WhenThereIsNoPreview() =>
        MusicPreviewMatcher.Match([Track(1, "Intro")], []).Should().BeEmpty();
}
