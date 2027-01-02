using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Says what time it is for the person of a contact.
/// </summary>
public static class OutboundContactTimes
{
    /// <summary>
    /// Returns the time zones the person can be in, as the evidence of a decision gave them.
    /// </summary>
    /// <param name="facts">The facts of the decision.</param>
    public static IReadOnlyList<string> GetTimeZoneIds(IEnumerable<OutboundFact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        return facts.FirstOrDefault(fact => fact.Key == OutboundFactKeys.Location)?.As<LocationFact>() is { } location
            ? [.. location.Places.SelectMany(place => place.TimeZoneIds).Distinct(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>
    /// Returns a moment as the clocks of the person show it. Zones with the same time at that moment share a line.
    /// </summary>
    /// <param name="utc">The moment.</param>
    /// <param name="timeZoneIds">The time zones the person can be in.</param>
    /// <returns>The times with the zones they are for.</returns>
    public static IReadOnlyList<(DateTime Local, IReadOnlyList<string> TimeZoneIds)> GetLocalTimes(DateTime utc, IEnumerable<string> timeZoneIds)
    {
        ArgumentNullException.ThrowIfNull(timeZoneIds);

        var moment = DateTime.SpecifyKind(utc, DateTimeKind.Utc);

        return
        [
            .. timeZoneIds
                .Where(id => TimeZoneInfo.TryFindSystemTimeZoneById(id, out _))
                .GroupBy(id => TimeZoneInfo.ConvertTimeFromUtc(moment, TimeZoneInfo.FindSystemTimeZoneById(id)))
                .OrderBy(group => group.Key)
                .Select(group => (group.Key, (IReadOnlyList<string>)[.. group])),
        ];
    }
}
