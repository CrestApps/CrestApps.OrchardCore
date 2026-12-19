using NodaTime;

namespace CrestApps.OrchardCore.ServiceLevels.Models;

/// <summary>
/// A completed service level timer as attainment reads it: what it measured, its target and how long the work took.
/// </summary>
/// <param name="Metric">The metric.</param>
/// <param name="Priority">The priority key the target was read for.</param>
/// <param name="PolicyId">The policy.</param>
/// <param name="TargetSeconds">The time allowed, in seconds of the timer's hours.</param>
/// <param name="ElapsedSeconds">The time the work took, in seconds of the timer's hours.</param>
/// <param name="CompletedUtc">When the work was done, in UTC.</param>
public sealed record ServiceLevelAttainmentTimer(string Metric, string Priority, string PolicyId, long TargetSeconds, long ElapsedSeconds, DateTime CompletedUtc);

/// <summary>
/// The attainment of a group of timers: how many were completed in a period and how many of those met their target.
/// </summary>
/// <param name="Metric">The metric.</param>
/// <param name="Priority">The priority key.</param>
/// <param name="Completed">The timers completed in the period.</param>
/// <param name="Met">Those that met their target.</param>
/// <param name="Percent">Met ÷ completed, as a percentage rounded to 2 places (midpoint away from zero), or
/// <see langword="null"/> when none was completed.</param>
public sealed record ServiceLevelAttainmentGroup(string Metric, string Priority, int Completed, int Met, decimal? Percent);

/// <summary>
/// Service level attainment: of the timers completed in a period, the share that met their target. A timer meets its
/// target when the work took no longer than it allowed (equal is met); running and cancelled timers don't count. A timer
/// belongs to the period of its completion's local date. Pure.
/// </summary>
public static class ServiceLevelAttainment
{
    /// <summary>
    /// Returns whether a completed timer met its target.
    /// </summary>
    /// <param name="elapsedSeconds">The time the work took.</param>
    /// <param name="targetSeconds">The time allowed.</param>
    /// <returns>Whether it met the target.</returns>
    public static bool IsMet(long elapsedSeconds, long targetSeconds)
        => elapsedSeconds <= targetSeconds;

    /// <summary>
    /// Returns met ÷ completed as a percentage, rounded to 2 places, midpoint away from zero.
    /// </summary>
    /// <param name="met">How many met their target.</param>
    /// <param name="completed">How many were completed.</param>
    /// <returns>The percentage, or <see langword="null"/> when none was completed.</returns>
    public static decimal? Percent(int met, int completed)
        => completed <= 0 ? null : Math.Round(100m * met / completed, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Returns whether an instant falls in a period of local dates.
    /// </summary>
    /// <param name="utc">The instant.</param>
    /// <param name="firstDay">The period's first day.</param>
    /// <param name="lastDay">The period's last day, included.</param>
    /// <param name="zone">The time zone the days are in.</param>
    /// <returns>Whether it is in the period.</returns>
    public static bool InPeriod(DateTime utc, DateOnly firstDay, DateOnly lastDay, DateTimeZone zone)
    {
        ArgumentNullException.ThrowIfNull(zone);

        var day = DateOnly.FromDateTime(Instant.FromDateTimeUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).InZone(zone).Date.ToDateTimeUnspecified());

        return day >= firstDay && day <= lastDay;
    }

    /// <summary>
    /// Works out the attainment per metric and priority of the timers completed in a period.
    /// </summary>
    /// <param name="timers">The completed timers.</param>
    /// <param name="firstDay">The period's first day.</param>
    /// <param name="lastDay">The period's last day, included.</param>
    /// <param name="zone">The time zone the days are in.</param>
    /// <returns>A group per metric and priority, by metric then priority.</returns>
    public static IReadOnlyList<ServiceLevelAttainmentGroup> Compute(IEnumerable<ServiceLevelAttainmentTimer> timers, DateOnly firstDay, DateOnly lastDay, DateTimeZone zone)
        => [.. (timers ?? [])
            .Where(timer => InPeriod(timer.CompletedUtc, firstDay, lastDay, zone))
            .GroupBy(timer => (timer.Metric ?? string.Empty, timer.Priority ?? string.Empty))
            .OrderBy(group => group.Key.Item1, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Item2, StringComparer.Ordinal)
            .Select(group =>
            {
                var completed = group.Count();
                var met = group.Count(timer => IsMet(timer.ElapsedSeconds, timer.TargetSeconds));

                return new ServiceLevelAttainmentGroup(group.Key.Item1, group.Key.Item2, completed, met, Percent(met, completed));
            })];
}
