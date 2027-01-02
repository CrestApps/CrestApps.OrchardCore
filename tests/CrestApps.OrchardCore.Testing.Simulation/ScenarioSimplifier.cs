namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// Makes a <see cref="Scenario{TOperation}"/> simpler: fewer operations, then fewer faults, then earlier ones, then fewer
/// switches between actors, then simpler values.
/// </summary>
/// <typeparam name="TOperation">The operations.</typeparam>
public sealed class ScenarioSimplifier<TOperation> : IScenarioSimplifier<Scenario<TOperation>>
{
    private readonly Func<TOperation, IEnumerable<TOperation>> _simplifyOperation;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScenarioSimplifier{TOperation}"/> class.
    /// </summary>
    /// <param name="simplifyOperation">Gets simpler forms of an operation, such as one with a smaller amount.</param>
    public ScenarioSimplifier(Func<TOperation, IEnumerable<TOperation>> simplifyOperation = null)
    {
        _simplifyOperation = simplifyOperation;
    }

    /// <inheritdoc/>
    public IEnumerable<Scenario<TOperation>> Simplify(Scenario<TOperation> scenario)
    {
        ArgumentNullException.ThrowIfNull(scenario);

        foreach (var operations in ListSimplifier.Remove(scenario.Operations))
        {
            yield return scenario with { Operations = operations };

            // A fault is at the n-th time something is done. Without the operations before it, it comes that much earlier.
            if (scenario.Faults.Items.Count > 0)
            {
                yield return scenario with
                {
                    Operations = operations,
                    Faults = Move(scenario.Faults, hit => hit - (scenario.Operations.Count - operations.Count)),
                };
            }
        }

        foreach (var faults in ListSimplifier.Remove(scenario.Faults.Items))
        {
            yield return scenario with { Faults = new FaultPlan(faults) };
        }

        if (scenario.Faults.Items.Any(item => item.Point.Hit > 1))
        {
            yield return scenario with { Faults = Move(scenario.Faults, _ => 1) };
            yield return scenario with { Faults = Move(scenario.Faults, hit => hit / 2) };
        }

        foreach (var schedule in ListSimplifier.Remove(scenario.Schedule))
        {
            // An empty schedule means that the seed decides, which isn't simpler.
            if (schedule.Count > 0)
            {
                yield return scenario with { Schedule = schedule };
            }
        }

        if (_simplifyOperation is null)
        {
            yield break;
        }

        for (var index = 0; index < scenario.Operations.Count; index++)
        {
            foreach (var simpler in _simplifyOperation(scenario.Operations[index]))
            {
                yield return scenario with { Operations = [.. scenario.Operations.Take(index), simpler, .. scenario.Operations.Skip(index + 1)] };
            }
        }
    }

    private static FaultPlan Move(FaultPlan plan, Func<int, int> move)
        => new([.. plan.Items
            .Select(item => item with { Point = item.Point with { Hit = Math.Max(1, move(item.Point.Hit)) } })
            .DistinctBy(item => item.Point)]);
}
