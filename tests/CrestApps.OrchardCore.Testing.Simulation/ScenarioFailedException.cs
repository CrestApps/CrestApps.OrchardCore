namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Thrown when a scenario breaks a rule. The message says how to repeat it.
/// </summary>
public sealed class ScenarioFailedException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ScenarioFailedException"/> class.
    /// </summary>
    /// <param name="ruleId">The rule.</param>
    /// <param name="message">The whole message.</param>
    public ScenarioFailedException(string ruleId, string message)
        : base(message)
    {
        RuleId = ruleId;
    }

    /// <summary>
    /// Gets the rule that didn't hold.
    /// </summary>
    public string RuleId { get; }
}
