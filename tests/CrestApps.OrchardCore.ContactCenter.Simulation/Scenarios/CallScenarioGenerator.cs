using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.OutboundRules.Reference;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Makes scenarios. Everything about one comes from its seed.
/// </summary>
public static class CallScenarioGenerator
{
    // The people calls are sent on to are never the ones who are called.
    private const int _firstOutsider = 1_000;

    private static readonly (DialerMode Mode, double Weight)[] _modes =
    [
        (DialerMode.Progressive, 4),
        (DialerMode.Power, 2),
        (DialerMode.Predictive, 2),
        (DialerMode.Preview, 1),
    ];

    private static readonly (CustomerAnswer Answer, double Weight)[] _answers =
    [
        (CustomerAnswer.Person, 50),
        (CustomerAnswer.Machine, 15),
        (CustomerAnswer.Nobody, 18),
        (CustomerAnswer.Busy, 7),
        (CustomerAnswer.Declined, 7),
        (CustomerAnswer.NotInService, 3),
    ];

    private static readonly (AgentAction Action, double Weight)[] _actions =
    [
        (AgentAction.IgnoresNextOffer, 3),
        (AgentAction.DeclinesNextOffer, 3),
        (AgentAction.DoubleClicksNextOffer, 3),
        (AgentAction.HangsUp, 3),
        (AgentAction.ReloadsPage, 2),
        (AgentAction.TakesBreak, 2),
        (AgentAction.ClosesLaptop, 1),
        (AgentAction.SignsOut, 1),
        (AgentAction.HoldsCall, 2),
        (AgentAction.TransfersToAgent, 2),
        (AgentAction.TransfersToQueue, 2),
        (AgentAction.TransfersOutside, 2),
    ];

    // Most people agreed, or a campaign that sells would call nobody.
    private static readonly (AgreementStrength? Strength, double Weight)[] _agreements =
    [
        (AgreementStrength.Signed, 7),
        (AgreementStrength.Said, 1),
        (AgreementStrength.Implied, 1),
        (null, 1),
    ];

    // The hours in UTC at which, in February, a day of selling begins or ends somewhere between New York and Los Angeles.
    private static readonly int[] _edges = [0, 1, 2, 3, 4, 5, 13, 14, 15, 16, 17];

    /// <summary>
    /// Makes a scenario.
    /// </summary>
    /// <param name="seed">The seed.</param>
    /// <param name="calls">How many people are called or call.</param>
    /// <param name="agents">How many agents work.</param>
    /// <param name="faults">What goes wrong, or <see langword="null"/> to let the seed decide.</param>
    /// <returns>The scenario.</returns>
    public static CallScenario Create(SimulationSeed seed, int calls, int agents, FaultPlan faults = null)
    {
        var random = new SimulationRandom(seed).Stream("scenario");
        var setup = random.Stream("setup");

        // The calls come as fast as the agents can take about one each minute.
        var length = (int)TimeSpan.FromMinutes(Math.Max(1.0, calls / (double)agents)).TotalMilliseconds;
        var sells = random.Stream("sells").NextBool(0.4);

        var settings = new CallSettings
        {
            Start = GetStart(setup.Stream("start"), sells, length),
            Sells = sells,
            Mode = setup.PickWeighted(_modes),
            CallsPerAgent = setup.Next(1, 3),
            DetectsMachines = setup.NextBool(0.5),
            MaxAttempts = setup.Next(1, 2),
        };

        var operations = new List<CallOperation>();

        for (var call = 1; call <= calls; call++)
        {
            var one = random.Stream($"call-{call}");
            var comesIn = one.NextBool(0.3);

            operations.Add(new CallOperation
            {
                Kind = comesIn ? CallOperationKind.CallIn : CallOperationKind.Record,
                AfterMs = comesIn || one.NextBool(0.5) ? one.Next(1_000, length) : 1_000,
                Person = call,
                Agreed = comesIn || !sells ? null : one.Stream("agreed").PickWeighted(_agreements),
                Customer = new CustomerPlan(
                    comesIn ? CustomerAnswer.Person : one.PickWeighted(_answers),
                    one.Next(800, 24_000),
                    one.Next(2_000, 90_000),
                    one.Next(4_000, comesIn ? 180_000 : 25_000)),
            });
        }

        for (var action = 1; action <= calls / 6; action++)
        {
            AddAction(operations, random.Stream($"action-{action}"), agents, length);
        }

        for (var stop = 1; stop <= calls / 10; stop++)
        {
            var one = random.Stream($"stop-{stop}");
            operations.Add(new CallOperation { Kind = CallOperationKind.Stops, AfterMs = one.Next(1_000, length), Person = one.Next(1, calls) });
        }

        if (setup.NextBool(0.05))
        {
            operations.Add(new CallOperation { Kind = CallOperationKind.Outage, AfterMs = setup.Next(1_000, length), DurationMs = setup.Next(5_000, 240_000) });
        }

        return new CallScenario(
            seed.ToString(),
            settings,
            [.. Enumerable.Range(1, agents).Select(number =>
            {
                var one = random.Stream($"agent-{number}");

                return new AgentPlan(number, one.Next(300, 2_500), one.Next(500, 12_000), one.NextBool(0.03) ? -1 : one.Next(1_000, 40_000));
            })],
            [.. operations.OrderBy(operation => operation.AfterMs)],
            faults);
    }

    // A campaign that sells runs across the moment at which it has to begin or stop somewhere. The days have a Sunday and a
    // public holiday among them.
    private static DateTimeOffset GetStart(SimulationRandom random, bool sells, int length)
    {
        var second = TimeSpan.FromMilliseconds(random.Next(0, 59_999));

        return sells
            ? new DateTimeOffset(2027, 2, 2, random.Pick(_edges), 0, 0, TimeSpan.Zero).AddDays(random.Next(0, 16)).AddMilliseconds(-random.Next(0, length)) + second
            : new DateTimeOffset(2027, 2, 2, 17, 0, 0, TimeSpan.Zero) + second;
    }

    private static void AddAction(List<CallOperation> operations, SimulationRandom random, int agents, int length)
    {
        var action = random.PickWeighted(_actions);
        var agent = random.Next(1, agents);
        var after = random.Next(1_000, length);
        operations.Add(new CallOperation
        {
            Kind = CallOperationKind.Agent,
            AfterMs = after,
            Agent = agent,
            Action = action,
            Person = action switch
            {
                AgentAction.TransfersToAgent => random.Next(1, agents),
                AgentAction.TransfersOutside => random.Next(_firstOutsider, People.Count),
                _ => 0,
            },
            Customer = action == AgentAction.TransfersOutside
                ? new CustomerPlan(random.PickWeighted(_answers), random.Next(800, 24_000), random.Next(2_000, 90_000), random.Next(4_000, 25_000))
                : null,
            DurationMs = action == AgentAction.HoldsCall ? random.Next(2_000, 60_000) : 0,
            WaitsForCall = SimulatedAgent.NeedsCall(action),
        });

        AgentAction? undone = action switch
        {
            AgentAction.TakesBreak => AgentAction.ComesBack,
            AgentAction.ClosesLaptop => AgentAction.OpensLaptop,
            AgentAction.SignsOut => AgentAction.SignsIn,
            _ => null,
        };

        if (undone is not null)
        {
            operations.Add(new CallOperation { Kind = CallOperationKind.Agent, AfterMs = after + random.Next(5_000, 240_000), Agent = agent, Action = undone });
        }
    }
}
