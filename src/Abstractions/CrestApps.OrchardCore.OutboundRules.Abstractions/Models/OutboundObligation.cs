namespace CrestApps.OrchardCore.OutboundRules.Models;

/// <summary>
/// A duty that comes with a permission to contact somebody, such as saying that an AI speaks. The path carries it out
/// and reports it with <see cref="Services.IOutboundObligationReporter"/>.
/// </summary>
/// <param name="Kind">The duty, one of <see cref="OutboundObligationKinds"/>.</param>
/// <param name="Value">What it needs, such as a number of seconds; or <see langword="null"/>.</param>
/// <param name="RuleId">The rule that asks for it.</param>
public sealed record OutboundObligation(
    string Kind,
    string Value,
    string RuleId);
