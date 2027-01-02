using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation.Tests;

/// <summary>
/// Small scenarios written by hand.
/// </summary>
internal static class TestScenarios
{
    /// <summary>
    /// The seed of scenarios in which nothing is left to it.
    /// </summary>
    public const string Seed = "v1:0000000000000001";

    /// <summary>
    /// A person who picks up, talks for a while, and hangs up.
    /// </summary>
    public static readonly CustomerPlan Talks = new(CustomerAnswer.Person, RingMs: 4_000, TalkMs: 20_000, PatienceMs: 15_000);

    /// <summary>
    /// A person who calls in and waits for two minutes.
    /// </summary>
    public static readonly CustomerPlan Waits = new(CustomerAnswer.Person, RingMs: 0, TalkMs: 20_000, PatienceMs: 120_000);

    /// <summary>
    /// A scenario with one record to call.
    /// </summary>
    /// <param name="customer">What the person does.</param>
    /// <param name="mode">How it is dialed.</param>
    /// <param name="faults">What goes wrong.</param>
    public static CallScenario OneRecord(CustomerPlan customer = null, DialerMode mode = DialerMode.Progressive, params PlannedFault[] faults)
        => Create(new CallSettings { Mode = mode }, agents: 1, [Record(1, customer)], faults);

    /// <summary>
    /// A scenario with one person who calls in.
    /// </summary>
    /// <param name="faults">What goes wrong.</param>
    public static CallScenario OneCaller(params PlannedFault[] faults)
        => Create(new CallSettings(), agents: 1, [CallIn(1)], faults);

    /// <summary>
    /// A scenario.
    /// </summary>
    /// <param name="settings">How the contact center is set up.</param>
    /// <param name="agents">How many agents work.</param>
    /// <param name="operations">What happens from outside.</param>
    /// <param name="faults">What goes wrong.</param>
    public static CallScenario Create(CallSettings settings, int agents, IReadOnlyList<CallOperation> operations, params PlannedFault[] faults)
        => new(
            Seed,
            settings,
            [.. Enumerable.Range(1, agents).Select(number => new AgentPlan(number, PhoneAnswersMs: 700, ClicksAfterMs: 2_000, WrapUpMs: 5_000))],
            operations,
            new FaultPlan(faults));

    public static CallOperation Record(int person, CustomerPlan customer = null, int afterMs = 1_000)
        => new() { Kind = CallOperationKind.Record, Person = person, AfterMs = afterMs, Customer = customer ?? Talks };

    public static CallOperation CallIn(int person, CustomerPlan customer = null, int afterMs = 1_000)
        => new() { Kind = CallOperationKind.CallIn, Person = person, AfterMs = afterMs, Customer = customer ?? Waits };

    public static CallOperation Agent(AgentAction action, int afterMs, int agent = 1)
        => new() { Kind = CallOperationKind.Agent, Agent = agent, AfterMs = afterMs, Action = action };

    public static PlannedFault Fault(string boundary, string name, string kind, int hit = 1, int milliseconds = 0)
        => new(new FaultPoint(boundary, name, hit), milliseconds > 0 ? CarrierFaults.After(kind, milliseconds) : new Fault(kind));
}
