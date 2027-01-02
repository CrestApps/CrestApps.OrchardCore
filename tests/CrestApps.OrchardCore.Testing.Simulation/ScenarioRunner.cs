namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Runs a scenario against what is tested. An exception is a broken rule too, named after its type.
/// </summary>
/// <typeparam name="TScenario">The type of the scenarios.</typeparam>
public sealed class ScenarioRunner<TScenario>
{
    private readonly Func<TScenario, CancellationToken, Task<ScenarioResult>> _run;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScenarioRunner{TScenario}"/> class.
    /// </summary>
    /// <param name="name">The name of the scenario type, for the failure file.</param>
    /// <param name="version">The version of the scenario type. It changes when an old file would mean something else.</param>
    /// <param name="run">Runs a scenario and says which rules didn't hold.</param>
    public ScenarioRunner(string name, int version, Func<TScenario, CancellationToken, Task<ScenarioResult>> run)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(run);

        Name = name;
        Version = version;
        _run = run;
    }

    /// <summary>
    /// Gets the name of the scenario type.
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// Gets the version of the scenario type.
    /// </summary>
    public int Version { get; }

    /// <summary>
    /// Runs a scenario.
    /// </summary>
    /// <param name="scenario">The scenario.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What happened.</returns>
    public async Task<ScenarioResult> RunAsync(TScenario scenario, CancellationToken cancellationToken = default)
    {
        try
        {
            return await _run(scenario, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            return new ScenarioResult(new SimulationTrace(), [new BrokenRule($"exception:{exception.GetType().Name}", exception.ToString())]);
        }
    }
}
