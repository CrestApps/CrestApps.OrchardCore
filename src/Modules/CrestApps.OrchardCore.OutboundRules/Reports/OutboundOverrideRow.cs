using CrestApps.OrchardCore.OutboundRules.Core.Models;

namespace CrestApps.OrchardCore.OutboundRules.Reports;

/// <summary>
/// One time a person set a refusal aside, with the decision it was for.
/// </summary>
/// <param name="Decision">The decision.</param>
/// <param name="Override">Who set the refusal aside, and why.</param>
public sealed record OutboundOverrideRow(OutboundDecisionRecord Decision, OutboundOverride Override);
