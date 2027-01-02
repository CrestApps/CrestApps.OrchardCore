namespace CrestApps.OrchardCore.OutboundRules.Reference;

/// <summary>
/// A place the person may be in. The first one is where their number is from.
/// </summary>
/// <param name="Code">The country, with the state or province when it is known: <c>US-FL</c>.</param>
/// <param name="TimeZoneId">The time zone, when it is known. Every zone of the place counts otherwise.</param>
public sealed record PossiblePlace(string Code, string TimeZoneId = null);
