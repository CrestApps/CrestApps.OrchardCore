namespace CrestApps.OrchardCore.OutboundRules.Rules;

/// <summary>
/// A place the person can be in, in one of its time zones.
/// </summary>
/// <param name="Jurisdiction">The place, such as <c>US-FL</c>.</param>
/// <param name="TimeZoneId">The time zone, as an IANA name.</param>
public sealed record RulePlace(
    string Jurisdiction,
    string TimeZoneId);
