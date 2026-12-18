using AwesomeAssertions;
using K7.Clients.Shared.Helpers;

namespace K7.Clients.ComponentTests.Helpers;

[TestFixture]
public sealed class SeekBarKeyPolicyTests
{
    [TestCase(true, false, false, false, SeekBarArrowAction.MoveCursor)]
    [TestCase(true, true, true, true, SeekBarArrowAction.MoveCursor)]
    [TestCase(false, false, false, true, SeekBarArrowAction.MoveFocus)]
    [TestCase(false, true, false, false, SeekBarArrowAction.MoveFocus)]
    [TestCase(false, true, false, true, SeekBarArrowAction.MoveCursor)]
    [TestCase(false, true, true, false, SeekBarArrowAction.SkipOrHold)]
    [TestCase(false, true, true, true, SeekBarArrowAction.SkipOrHold)]
    public void OnArrow_ShouldFollowFocusAndLayout(
        bool editing, bool barFocused, bool afterSkip, bool barOnOwnLine, SeekBarArrowAction expected)
    {
        SeekBarKeyPolicy.OnArrow(editing, barFocused, afterSkip, barOnOwnLine).Should().Be(expected);
    }

    [TestCase(true, false, SeekBarSelectAction.CommitEdit)]
    [TestCase(true, true, SeekBarSelectAction.CommitEdit)]
    [TestCase(false, false, SeekBarSelectAction.BeginEdit)]
    [TestCase(false, true, SeekBarSelectAction.TogglePlayPause)]
    public void OnSelect_ShouldFollowLayout(bool editing, bool barOnOwnLine, SeekBarSelectAction expected)
    {
        SeekBarKeyPolicy.OnSelect(editing, barOnOwnLine).Should().Be(expected);
    }

    [TestCase(false, false, true, SeekBarKeyHint.None)]
    [TestCase(false, true, false, SeekBarKeyHint.PressSelectToNavigate)]
    [TestCase(false, true, true, SeekBarKeyHint.UseArrowsToNavigate)]
    [TestCase(true, true, false, SeekBarKeyHint.ConfirmOrCancel)]
    [TestCase(true, false, true, SeekBarKeyHint.ConfirmOrCancel)]
    public void GetHint_ShouldDescribeWhatTheKeysDo(
        bool editing, bool barFocused, bool barOnOwnLine, SeekBarKeyHint expected)
    {
        SeekBarKeyPolicy.GetHint(editing, barFocused, barOnOwnLine).Should().Be(expected);
    }
}
