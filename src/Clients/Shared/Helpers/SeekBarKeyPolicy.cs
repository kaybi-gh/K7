namespace K7.Clients.Shared.Helpers;

public enum SeekBarArrowAction
{
    /// <summary>Left / Right go to the next control.</summary>
    MoveFocus,

    /// <summary>Short press skips by the configured duration, hold moves the cursor.</summary>
    SkipOrHold,

    /// <summary>Left / Right move the cursor. Select confirms, Back cancels.</summary>
    MoveCursor
}

public enum SeekBarSelectAction
{
    BeginEdit,
    CommitEdit,
    TogglePlayPause
}

public enum SeekBarKeyHint
{
    None,
    PressSelectToNavigate,
    UseArrowsToNavigate,
    ConfirmOrCancel
}

/// <summary>
/// What the keyboard and the TV remote do on the video seek bar, shared by the native and web
/// players. A bar alone on its line (two-line controls) takes Left / Right directly: there is no
/// neighbour to reach. On one line the buttons sit next to it, so Select enters the bar first.
/// </summary>
public static class SeekBarKeyPolicy
{
    public static SeekBarArrowAction OnArrow(bool editing, bool barFocused, bool afterSkip, bool barOnOwnLine)
    {
        if (editing)
            return SeekBarArrowAction.MoveCursor;

        if (!barFocused)
            return SeekBarArrowAction.MoveFocus;

        // The bar came up with a short skip: the next presses go on skipping.
        if (afterSkip)
            return SeekBarArrowAction.SkipOrHold;

        return barOnOwnLine ? SeekBarArrowAction.MoveCursor : SeekBarArrowAction.MoveFocus;
    }

    public static SeekBarSelectAction OnSelect(bool editing, bool barOnOwnLine)
    {
        if (editing)
            return SeekBarSelectAction.CommitEdit;

        return barOnOwnLine ? SeekBarSelectAction.TogglePlayPause : SeekBarSelectAction.BeginEdit;
    }

    public static SeekBarKeyHint GetHint(bool editing, bool barFocused, bool barOnOwnLine)
    {
        if (editing)
            return SeekBarKeyHint.ConfirmOrCancel;

        if (!barFocused)
            return SeekBarKeyHint.None;

        return barOnOwnLine ? SeekBarKeyHint.UseArrowsToNavigate : SeekBarKeyHint.PressSelectToNavigate;
    }
}
