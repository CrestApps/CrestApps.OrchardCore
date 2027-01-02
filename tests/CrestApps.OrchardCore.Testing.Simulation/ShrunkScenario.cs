namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// The smallest scenario found that still breaks the rule.
/// </summary>
/// <typeparam name="TScenario">The type of the scenarios.</typeparam>
/// <param name="Scenario">The scenario.</param>
/// <param name="Result">How its run ended.</param>
/// <param name="Runs">How many runs it took to find it.</param>
public sealed record ShrunkScenario<TScenario>(TScenario Scenario, ScenarioResult Result, int Runs);
