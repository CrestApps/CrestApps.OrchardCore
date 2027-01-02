using System.Text.Json;

namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Runs scenarios until one breaks a rule, makes that one smaller, writes its failure file and fails with a message that
/// says how to repeat it. With <see cref="ReplayVariable"/> set, only the scenario of that file runs.
/// </summary>
/// <typeparam name="TScenario">The type of the scenarios.</typeparam>
public sealed class ScenarioCheck<TScenario>
{
    /// <summary>
    /// The environment variable that names a failure file to repeat.
    /// </summary>
    public const string ReplayVariable = "CRESTAPPS_SIMULATION_REPLAY";

    private readonly ScenarioRunner<TScenario> _runner;
    private readonly ScenarioShrinker<TScenario> _shrinker;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScenarioCheck{TScenario}"/> class.
    /// </summary>
    /// <param name="runner">Runs a scenario.</param>
    /// <param name="simplifier">Makes a failing one smaller.</param>
    public ScenarioCheck(ScenarioRunner<TScenario> runner, IScenarioSimplifier<TScenario> simplifier)
    {
        _runner = runner;
        _shrinker = new ScenarioShrinker<TScenario>(runner, simplifier);
    }

    /// <summary>
    /// Gets or sets the folder failure files are written to.
    /// </summary>
    public string FailureFolder { get; set; } = Path.Combine(Path.GetTempPath(), "simulation-failures");

    /// <summary>
    /// Gets or sets how the scenario of a run is fixed once it failed, so that what was drawn in the run happens again while
    /// it gets smaller. The default keeps the scenario as it is.
    /// </summary>
    public Func<TScenario, ScenarioResult, TScenario> Fix { get; set; } = (scenario, _) => scenario;

    /// <summary>
    /// Gets or sets how a scenario is told in the message of a failure.
    /// </summary>
    public Func<TScenario, string> Describe { get; set; } = scenario => JsonSerializer.Serialize(scenario);

    /// <summary>
    /// Gets or sets how the seed of a scenario is read, for the file and the message.
    /// </summary>
    public Func<TScenario, string> GetSeed { get; set; } = _ => null;

    /// <summary>
    /// Runs scenarios.
    /// </summary>
    /// <param name="scenarios">The scenarios. They are made one by one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many ran.</returns>
    /// <exception cref="ScenarioFailedException">Thrown when one broke a rule.</exception>
    public async Task<int> RunAsync(IEnumerable<TScenario> scenarios, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scenarios);

        if (Environment.GetEnvironmentVariable(ReplayVariable) is { Length: > 0 } path)
        {
            await ReplayAsync(path, cancellationToken);

            return 1;
        }

        var count = 0;

        foreach (var scenario in scenarios)
        {
            count++;
            var result = await _runner.RunAsync(scenario, cancellationToken);

            if (result.BrokenRules.Count > 0)
            {
                await FailAsync(scenario, result, cancellationToken);
            }
        }

        return count;
    }

    /// <summary>
    /// Runs the scenario of a failure file again.
    /// </summary>
    /// <param name="path">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <exception cref="ScenarioFailedException">Thrown when it breaks a rule.</exception>
    public async Task ReplayAsync(string path, CancellationToken cancellationToken = default)
    {
        var file = await FailureFile<TScenario>.ReadAsync(path, _runner, cancellationToken);
        var result = await _runner.RunAsync(file.Scenario, cancellationToken);

        if (result.BrokenRules.Count > 0)
        {
            var broken = result.BrokenRules.FirstOrDefault(rule => rule.RuleId == file.RuleId) ?? result.BrokenRules[0];

            throw new ScenarioFailedException(broken.RuleId, $"The scenario of '{path}' still breaks the rule '{broken.RuleId}': {broken.Message}\n{Describe(file.Scenario)}");
        }
    }

    private async Task FailAsync(TScenario scenario, ScenarioResult result, CancellationToken cancellationToken)
    {
        var ruleId = result.BrokenRules[0].RuleId;
        var original = Fix(scenario, result);
        var shrunk = await _shrinker.ShrinkAsync(original, result, ruleId, cancellationToken);
        var broken = shrunk.Result.BrokenRules.First(rule => rule.RuleId == ruleId);
        var seed = GetSeed(scenario);
        var path = Path.Combine(FailureFolder, $"{string.Concat(ruleId.Select(letter => char.IsLetterOrDigit(letter) ? letter : '-'))}-{result.Trace.GetHash()[..12]}.json");

        await new FailureFile<TScenario>
        {
            ScenarioType = _runner.Name,
            ScenarioVersion = _runner.Version,
            Commit = Environment.GetEnvironmentVariable("GITHUB_SHA"),
            Seed = seed,
            RuleId = ruleId,
            Message = broken.Message,
            State = broken.State,
            Scenario = shrunk.Scenario,
            Original = original,
            Trace = shrunk.Result.Trace.Entries,
        }.WriteAsync(path, cancellationToken);

        throw new ScenarioFailedException(ruleId, $"""
            The rule '{ruleId}' didn't hold: {broken.Message}
            Seed: {seed}
            Smallest scenario, after {shrunk.Runs} runs: {Describe(shrunk.Scenario)}
            Repeat it: {ReplayVariable}={path}
            """);
    }
}
