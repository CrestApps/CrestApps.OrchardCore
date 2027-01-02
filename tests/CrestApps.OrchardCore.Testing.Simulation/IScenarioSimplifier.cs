namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Knows how a scenario gets simpler.
/// </summary>
/// <typeparam name="TScenario">The type of the scenarios.</typeparam>
public interface IScenarioSimplifier<TScenario>
{
    /// <summary>
    /// Gets simpler scenarios, those that take the most away first.
    /// </summary>
    /// <param name="scenario">The scenario.</param>
    /// <returns>The simpler ones. They are made one by one, so this may go on for long.</returns>
    IEnumerable<TScenario> Simplify(TScenario scenario);
}
