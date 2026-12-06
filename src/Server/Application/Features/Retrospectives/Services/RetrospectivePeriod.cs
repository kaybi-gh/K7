namespace K7.Server.Application.Features.Retrospectives.Services;

/// <summary>
/// The days a retrospective covers, both included, read in the time zone of its owner: a play
/// at 23:30 on December 31 belongs to the year it was heard in, not to the UTC one.
/// </summary>
public sealed record RetrospectivePeriod(DateOnly From, DateOnly To, TimeZoneInfo TimeZone)
{
    /// <summary>Longest range accepted, so that one request cannot load a whole history.</summary>
    public const int MaxDays = 366;

    public DateTime FromUtc => ToUtc(From);

    /// <summary>First instant after the period.</summary>
    public DateTime ToUtcExclusive => ToUtc(To.AddDays(1));

    /// <summary>The calendar year when the period is exactly one.</summary>
    public int? Year =>
        From.Year == To.Year && From is { Month: 1, Day: 1 } && To is { Month: 12, Day: 31 }
            ? From.Year
            : null;

    public bool IsValid => To >= From && To.DayNumber - From.DayNumber < MaxDays;

    public static RetrospectivePeriod ForYear(int year, TimeZoneInfo timeZone) =>
        new(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31), timeZone);

    /// <summary>
    /// The time zone named by an IANA or Windows id, UTC when it is missing or unknown.
    /// </summary>
    public static TimeZoneInfo ResolveTimeZone(string? timeZoneId) =>
        !string.IsNullOrWhiteSpace(timeZoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId.Trim(), out var zone)
            ? zone
            : TimeZoneInfo.Utc;

    public DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZone);

    private DateTime ToUtc(DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified);

        // Midnight can fall in the hour a daylight saving change skips.
        if (TimeZone.IsInvalidTime(local))
            local = local.AddHours(1);

        return TimeZoneInfo.ConvertTimeToUtc(local, TimeZone);
    }
}
