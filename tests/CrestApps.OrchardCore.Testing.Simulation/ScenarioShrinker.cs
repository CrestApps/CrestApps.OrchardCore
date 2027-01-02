namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Makes a failing scenario smaller while it keeps breaking the same rule.
/// </summary>
/// <typeparam name="TScenario">The type of the scenarios.</typeparam>
public sealed class ScenarioShrinker<TScenario>
{
    /// <summary>
    /// How many runs a shrinker takes when nothing else is said.
    /// </summary>
    public const int DefaultMaximumRuns = 200;

    private readonly ScenarioRunner<TScenario> _runner;
    private readonly IScenarioSimplifier<TScenario> _simplifier;
    private readonly int _maximumRuns;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScenarioShrinker{TScenario}"/> class.
    /// </summary>
    /// <param name="runner">Runs a scenario.</param>
    /// <param name="simplifier">Gives simpler ones.</param>
    /// <param name="maximumRuns">How many runs to take at most.</param>
    public ScenarioShrinker(ScenarioRunner<TScenario> runner, IScenarioSimplifier<TScenario> simplifier, int maximumRuns = DefaultMaximumRuns)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(simplifier);

        _runner = runner;
        _simplifier = simplifier;
        _maximumRuns = maximumRuns;
    }

    /// <summary>
    /// Makes a scenario smaller.
    /// </summary>
    /// <param name="scenario">The scenario that fails.</param>
    /// <param name="result">How its run ended.</param>
    /// <param name="ruleId">The rule that has to stay broken. A smaller scenario that breaks another rule is another defect.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The smallest one found.</returns>
    public async Task<ShrunkScenario<TScenario>> ShrinkAsync(TScenario scenario, ScenarioResult result, string ruleId, CancellationToken cancellationToken = default)
    {
        var smallest = new ShrunkScenario<TScenario>(scenario, result, 0);
        var runs = 0;
        var isSmaller = true;

        while (isSmaller)
        {
            isSmaller = false;

            foreach (var candidate in _simplifier.Simplify(smallest.Scenario))
            {
                if (runs == _maximumRuns)
                {
                    return smallest with { Runs = runs };
                }

                runs++;
                var candidateResult = await _runner.RunAsync(candidate, cancellationToken);

                if (candidateResult.Breaks(ruleId))
                {
                    smallest = new ShrunkScenario<TScenario>(candidate, candidateResult, runs);
                    isSmaller = true;

                    break;
                }
            }
        }

        return smallest with { Runs = runs };
    }
}
