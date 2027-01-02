using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// A whole run: who works, who is called or calls, and what goes wrong.
/// </summary>
/// <param name="Seed">What the delays of the carrier come from.</param>
/// <param name="Settings">How the contact center is set up.</param>
/// <param name="Agents">Who works.</param>
/// <param name="Operations">What happens from outside.</param>
/// <param name="Faults">What goes wrong, or <see langword="null"/> to let the seed decide.</param>
public sealed record CallScenario(
    string Seed,
    CallSettings Settings,
    IReadOnlyList<AgentPlan> Agents,
    IReadOnlyList<CallOperation> Operations,
    FaultPlan Faults);
