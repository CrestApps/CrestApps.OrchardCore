using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Makes a scenario that goes wrong smaller: fewer calls, fewer agents, fewer faults, and then simpler ones. What takes
/// away most comes first, since every try is a whole run.
/// </summary>
public sealed class CallScenarioSimplifier : IScenarioSimplifier<CallScenario>
{
    private static readonly CustomerPlan _plainCustomer = new(CustomerAnswer.Person, RingMs: 4_000, TalkMs: 20_000, PatienceMs: 15_000);
    private static readonly AgentPlan _plainAgent = new(0, PhoneAnswersMs: 700, ClicksAfterMs: 2_000, WrapUpMs: 5_000);

    /// <inheritdoc/>
    public IEnumerable<CallScenario> Simplify(CallScenario scenario)
    {
        ArgumentNullException.ThrowIfNull(scenario);

        return SimplifyAll(scenario).Where(candidate => candidate != scenario);
    }

    private static IEnumerable<CallScenario> SimplifyAll(CallScenario scenario)
    {
        var faults = scenario.Faults ?? FaultPlan.None;

        foreach (var operations in ListSimplifier.Remove(scenario.Operations))
        {
            yield return scenario with { Operations = operations };

            // A fault is at the n-th time something is done. Without the calls before it, it comes earlier.
            if (faults.Items.Any(item => item.Point.Hit > 1))
            {
                yield return scenario with
                {
                    Operations = operations,
                    Faults = Move(faults, hit => hit * Math.Max(1, operations.Count) / scenario.Operations.Count),
                };
            }
        }

        foreach (var agents in ListSimplifier.Remove(scenario.Agents).Where(agents => agents.Count > 0))
        {
            yield return scenario with
            {
                Agents = agents,
                Operations = [.. scenario.Operations.Where(operation => IsPossible(operation, agents))],
            };
        }

        foreach (var items in ListSimplifier.Remove(faults.Items))
        {
            yield return scenario with { Faults = new FaultPlan(items) };
        }

        if (faults.Items.Any(item => item.Point.Hit > 1))
        {
            yield return scenario with { Faults = Move(faults, _ => 1) };
            yield return scenario with { Faults = Move(faults, hit => hit / 2) };
        }

        foreach (var settings in SimplifySettings(scenario.Settings))
        {
            yield return scenario with { Settings = settings };
        }

        for (var index = 0; index < scenario.Operations.Count; index++)
        {
            foreach (var simpler in SimplifyOperation(scenario.Operations[index]))
            {
                yield return scenario with { Operations = [.. scenario.Operations.Take(index), simpler, .. scenario.Operations.Skip(index + 1)] };
            }
        }

        for (var index = 0; index < scenario.Agents.Count; index++)
        {
            var plain = _plainAgent with { Number = scenario.Agents[index].Number };

            if (scenario.Agents[index] != plain)
            {
                yield return scenario with { Agents = [.. scenario.Agents.Take(index), plain, .. scenario.Agents.Skip(index + 1)] };
            }
        }
    }

    private static bool IsPossible(CallOperation operation, IReadOnlyList<AgentPlan> agents)
        => operation.Kind != CallOperationKind.Agent ||
            (agents.Any(agent => agent.Number == operation.Agent) &&
                (operation.Action != AgentAction.TransfersToAgent || agents.Any(agent => agent.Number == operation.Person)));

    private static IEnumerable<CallSettings> SimplifySettings(CallSettings settings)
    {
        CallSettings[] simpler =
        [
            settings with { Mode = DialerMode.Progressive },
            settings with { CallsPerAgent = 1 },
            settings with { DetectsMachines = false },
            settings with { MaxAttempts = 1 },
            settings with { Sells = false },
        ];

        return simpler.Where(candidate => candidate != settings);
    }

    private static IEnumerable<CallOperation> SimplifyOperation(CallOperation operation)
    {
        if (operation.Customer is not null && operation.Customer != _plainCustomer)
        {
            yield return operation with { Customer = _plainCustomer };
        }

        if (operation.AfterMs > 1_000)
        {
            yield return operation with { AfterMs = 1_000 };
            yield return operation with { AfterMs = Math.Max(1_000, operation.AfterMs / 2) };
        }
    }

    private static FaultPlan Move(FaultPlan plan, Func<int, int> move)
        => new([.. plan.Items
            .Select(item => item with { Point = item.Point with { Hit = Math.Max(1, move(item.Point.Hit)) } })
            .DistinctBy(item => item.Point)]);
}
