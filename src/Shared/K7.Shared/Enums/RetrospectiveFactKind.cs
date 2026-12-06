namespace K7.Shared.Enums;

/// <summary>
/// Something a retrospective says that most others do not. Each kind only shows up when the
/// period stands out for it, so two users rarely read the same ones. The order is the order
/// of preference when there are more than a slide can hold: the rarest first.
/// </summary>
public enum RetrospectiveFactKind
{
    /// <summary>A title nobody else on the server played over the period. Never told to someone else.</summary>
    OnlyOne,

    /// <summary>An album played a lot within a few days, then left alone.</summary>
    Obsession,

    /// <summary>An artist never played before the period that ends among the most played.</summary>
    NewFavorite,

    /// <summary>A serie watched from the first episode to the last.</summary>
    SerieCompleted,

    /// <summary>A title rated far from what the public says of it. Never told to someone else.</summary>
    AgainstTheGrain,

    /// <summary>An artist that comes back on the same day of the week.</summary>
    WeeklyRitual,

    /// <summary>A movie watched three times or more.</summary>
    Rewatch,

    /// <summary>The oldest and the most recent titles played, when decades apart.</summary>
    TimeTravel,

    /// <summary>An artist played in nearly every month.</summary>
    Faithful,

    /// <summary>An artist of whom many different tracks were played.</summary>
    Discography,

    /// <summary>What opened the period and, once it is over, what closed it.</summary>
    Bookends
}

/// <summary>A second title next to the personality, earned by what was rated and reviewed.</summary>
public enum RetrospectiveDistinction
{
    /// <summary>Wrote many reviews.</summary>
    Critic,

    /// <summary>Rated many titles.</summary>
    Rater,

    /// <summary>Rates low on average.</summary>
    ToughJudge,

    /// <summary>Rates high on average.</summary>
    Generous
}
