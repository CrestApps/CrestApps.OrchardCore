using CrestApps.OrchardCore.OutboundRules.Data;

namespace CrestApps.OrchardCore.OutboundRules.Core.Facts;

/// <summary>
/// Chooses the time zones of a place.
/// </summary>
public static class PlaceTimeZones
{
    /// <summary>
    /// Returns the time zones of a place that the evidence names as well, or all of its zones when they don't agree: a
    /// guess that is too narrow could allow a call at night.
    /// </summary>
    /// <param name="ruleSet">The rules, which hold the zones of each place.</param>
    /// <param name="jurisdiction">The place.</param>
    /// <param name="timeZoneIds">The time zones the evidence names.</param>
    public static string[] Narrow(OutboundRuleSet ruleSet, string jurisdiction, IReadOnlyCollection<string> timeZoneIds)
    {
        ArgumentNullException.ThrowIfNull(ruleSet);
        ArgumentNullException.ThrowIfNull(timeZoneIds);

        var all = ruleSet.GetJurisdiction(jurisdiction)?.TimeZoneIds ?? [];

        if (all.Length == 0)
        {
            return [.. timeZoneIds];
        }

        var common = all.Where(zone => timeZoneIds.Contains(zone, StringComparer.OrdinalIgnoreCase)).ToArray();

        return common.Length == 0 ? all : common;
    }
}
