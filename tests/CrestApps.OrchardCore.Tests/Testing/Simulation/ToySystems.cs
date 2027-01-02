using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.Tests.Testing.Simulation;

/// <summary>
/// Small systems with one defect each, of the kinds simulations are for. Each run says whether the rule held.
/// </summary>
internal static class ToySystems
{
    private static readonly DateTimeOffset _start = new(2027, 3, 1, 0, 0, 0, TimeSpan.Zero);

    public static IReadOnlyDictionary<string, Func<Scenario<ToyOperation>, ScenarioResult>> All { get; } = new Dictionary<string, Func<Scenario<ToyOperation>, ScenarioResult>>(StringComparer.Ordinal)
    {
        ["lost update"] = LostUpdate,
        ["double send"] = DoubleSend,
        ["missing expiry"] = MissingExpiry,
        ["wrong order"] = WrongOrder,
        ["rounding"] = Rounding,
        ["oversell"] = Oversell,
        ["refund twice"] = RefundTwice,
        ["closing time"] = ClosingTime,
        ["leak after cancel"] = LeakAfterCancel,
        ["forgets a stop"] = ForgetsAStop,
    };

    public static Scenario<ToyOperation> Create(ulong seed)
    {
        var random = new SimulationRandom(new SimulationSeed(seed));
        var operations = random.Stream("operations");

        return new Scenario<ToyOperation>(
            new SimulationSeed(seed).ToString(),
            [.. Enumerable.Range(0, operations.Next(20, 60)).Select(_ => new ToyOperation(
                operations.PickWeighted([("add", 5.0), ("take", 4.0), ("cancel", 1.0), ("wait", 2.0)]),
                operations.Next(0, 3),
                operations.Next(0, 100)))],
            FaultPlan.None,
            []);
    }

    // Two at once: the second reads before the first writes.
    private static ScenarioResult LostUpdate(Scenario<ToyOperation> scenario)
    {
        var random = new SimulationRandom(SimulationSeed.Parse(scenario.Seed)).Stream("races");
        int total = 0, expected = 0;

        for (var index = 0; index < scenario.Operations.Count; index++)
        {
            var isRace = scenario.Operations[index] is { Kind: "add", Value: > 90 } && index + 1 < scenario.Operations.Count && random.NextBool(1);
            var read = total;
            expected += scenario.Operations[index].Value;
            total = read + scenario.Operations[index].Value;

            if (isRace)
            {
                expected += scenario.Operations[++index].Value;
                total = read + scenario.Operations[index].Value;
            }
        }

        return Check("total", total == expected, $"{total} instead of {expected}");
    }

    // The carrier delivers a notice again, and nothing remembers the first.
    private static ScenarioResult DoubleSend(Scenario<ToyOperation> scenario)
    {
        var faults = CreateFaults(scenario, new FaultRate("carrier", "notice", 0.05, "duplicate"));
        var sent = 0;

        foreach (var _ in scenario.Operations)
        {
            sent += faults.Pass("carrier", "notice") is null ? 1 : 2;
        }

        return Check("once", sent == scenario.Operations.Count, $"{sent} sent for {scenario.Operations.Count}") with { Faults = faults.Happened };
    }

    // A reservation made by "take" is never let go.
    private static ScenarioResult MissingExpiry(Scenario<ToyOperation> scenario)
    {
        var queue = new SimulationQueue(_start);
        var reserved = new Dictionary<int, DateTimeOffset>();
        var isStuck = false;

        foreach (var operation in scenario.Operations)
        {
            if (operation.Kind == "take")
            {
                reserved.TryAdd(operation.Key, queue.Clock.GetUtcNow());
            }
            else if (operation.Kind == "add")
            {
                reserved.Remove(operation.Key);
            }
            else if (operation.Kind == "wait")
            {
                queue.RunUntilAsync(queue.Clock.GetUtcNow().AddMinutes(operation.Value)).GetAwaiter().GetResult();
            }

            isStuck |= reserved.Values.Any(since => queue.Clock.GetUtcNow() - since > TimeSpan.FromMinutes(60));
        }

        return Check("expiry", !isStuck, "reserved for more than an hour");
    }

    // A late event overwrites a newer one.
    private static ScenarioResult WrongOrder(Scenario<ToyOperation> scenario)
    {
        var faults = CreateFaults(scenario, new FaultRate("carrier", "event", 0.05, "late"));
        ToyOperation held = null;
        int state = 0, expected = 0;

        foreach (var operation in scenario.Operations)
        {
            expected = operation.Value;

            if (faults.Pass("carrier", "event") is not null && held is null)
            {
                held = operation;

                continue;
            }

            state = operation.Value;

            if (held is not null)
            {
                state = held.Value;
                held = null;
            }
        }

        return Check("newest", held is not null || state == expected, $"{state} instead of {expected}") with { Faults = faults.Happened };
    }

    // A share of each amount is rounded on its own.
    private static ScenarioResult Rounding(Scenario<ToyOperation> scenario)
    {
        var total = scenario.Operations.Sum(operation => operation.Value);
        var shares = scenario.Operations.Sum(operation => Math.Round(operation.Value / 3m, 0)) * 3;

        return Check("sum", Math.Abs(shares - total) <= 3, $"{shares} instead of {total}");
    }

    private static ScenarioResult Oversell(Scenario<ToyOperation> scenario)
    {
        var stock = new int[4];

        foreach (var operation in scenario.Operations)
        {
            if (operation.Kind == "add")
            {
                stock[operation.Key] += operation.Value;
            }
            else if (operation.Kind == "take" && stock[operation.Key] > 0)
            {
                stock[operation.Key] -= operation.Value;
            }
        }

        return Check("stock", stock.All(count => count >= 0), "less than nothing in stock");
    }

    // A refund whose answer got lost is made again.
    private static ScenarioResult RefundTwice(Scenario<ToyOperation> scenario)
    {
        var faults = CreateFaults(scenario, new FaultRate("bank", "refund", 0.1, "timeout-after-effect"));
        int paid = 0, refunded = 0;

        foreach (var operation in scenario.Operations)
        {
            if (operation.Kind == "add")
            {
                paid += operation.Value;
            }
            else if (operation.Kind == "cancel" && paid - refunded >= operation.Value)
            {
                refunded += faults.Pass("bank", "refund") is null ? operation.Value : 2 * operation.Value;
            }
        }

        return Check("refund", refunded <= paid, $"{refunded} back of {paid}") with { Faults = faults.Happened };
    }

    private static ScenarioResult ClosingTime(Scenario<ToyOperation> scenario)
    {
        var late = scenario.Operations.FirstOrDefault(operation => operation is { Kind: "add", Value: <= 21 and >= 21 });

        return Check("hours", late is null, "a call at closing time");
    }

    private static ScenarioResult LeakAfterCancel(Scenario<ToyOperation> scenario)
    {
        var held = new List<int>();
        var active = new HashSet<int>();

        foreach (var operation in scenario.Operations)
        {
            if (operation.Kind == "take" && active.Add(operation.Key))
            {
                held.Add(operation.Key);
            }
            else if (operation.Kind == "add" && active.Remove(operation.Key))
            {
                held.Remove(operation.Key);
            }
            else if (operation.Kind == "cancel")
            {
                active.Remove(operation.Key);
            }
        }

        return Check("held", held.Count == active.Count, $"{held.Count} held for {active.Count}");
    }

    // A stop is remembered for the last three people only.
    private static ScenarioResult ForgetsAStop(Scenario<ToyOperation> scenario)
    {
        var stopped = new HashSet<int>();
        var remembered = new Queue<int>();
        var isWrong = false;

        foreach (var operation in scenario.Operations)
        {
            var person = operation.Value % 10;

            if (operation.Kind == "take" && stopped.Add(person))
            {
                remembered.Enqueue(person);

                if (remembered.Count > 3)
                {
                    remembered.Dequeue();
                }
            }

            isWrong |= operation.Kind == "add" && stopped.Contains(person) && !remembered.Contains(person);
        }

        return Check("stop", !isWrong, "somebody who stopped was contacted");
    }

    // A scenario that hasn't run yet has no faults of its own: they are drawn, and then written into it.
    private static FaultInjector CreateFaults(Scenario<ToyOperation> scenario, FaultRate rate)
        => scenario.Faults == FaultPlan.None
            ? new FaultInjector([rate], new SimulationRandom(SimulationSeed.Parse(scenario.Seed)).Stream("faults"))
            : new FaultInjector(scenario.Faults);

    private static ScenarioResult Check(string ruleId, bool holds, string message)
        => new(new SimulationTrace(), holds ? [] : [new BrokenRule(ruleId, message)]);
}
