namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// A rule that didn't hold.
/// </summary>
/// <param name="RuleId">The id of the rule.</param>
/// <param name="Message">What was wrong.</param>
/// <param name="State">What the run looked like then, by name, such as the state before and after.</param>
public sealed record BrokenRule(string RuleId, string Message, IReadOnlyDictionary<string, string> State = null);
