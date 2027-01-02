namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// A run that broke a rule.
/// </summary>
/// <param name="RuleId">The rule.</param>
/// <param name="Group">What failures with the same cause have in common: the rule and what last happened.</param>
/// <param name="Seed">The seed of the run.</param>
/// <param name="Message">What is wrong.</param>
/// <param name="File">The failure file, if one was written.</param>
internal sealed record RunFailure(string RuleId, string Group, string Seed, string Message, string File);
