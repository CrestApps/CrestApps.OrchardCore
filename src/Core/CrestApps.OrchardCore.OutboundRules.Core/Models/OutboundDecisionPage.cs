namespace CrestApps.OrchardCore.OutboundRules.Core.Models;

/// <summary>
/// A page of decisions, newest first.
/// </summary>
/// <param name="Count">How many there are on all pages.</param>
/// <param name="Decisions">The decisions of the page.</param>
public sealed record OutboundDecisionPage(
    int Count,
    IReadOnlyList<OutboundDecisionRecord> Decisions);
