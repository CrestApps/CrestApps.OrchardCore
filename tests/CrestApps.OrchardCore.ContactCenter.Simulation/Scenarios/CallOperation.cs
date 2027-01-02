using CrestApps.OrchardCore.OutboundRules.Reference;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// One thing that comes from outside in a run. Everything random about it was decided when the scenario was made, so that
/// leaving out one operation changes nothing about the others.
/// </summary>
public sealed record CallOperation
{
    /// <summary>
    /// Gets what it is.
    /// </summary>
    public required CallOperationKind Kind { get; init; }

    /// <summary>
    /// Gets how long after the start it happens.
    /// </summary>
    public int AfterMs { get; init; }

    /// <summary>
    /// Gets which person it is about: 1 and up.
    /// </summary>
    public int Person { get; init; }

    /// <summary>
    /// Gets what the person does on the call.
    /// </summary>
    public CustomerPlan Customer { get; init; }

    /// <summary>
    /// Gets which agent it is about.
    /// </summary>
    public int Agent { get; init; }

    /// <summary>
    /// Gets what the agent does.
    /// </summary>
    public AgentAction? Action { get; init; }

    /// <summary>
    /// Gets how long it lasts, for an outage or a hold.
    /// </summary>
    public int DurationMs { get; init; }

    /// <summary>
    /// Gets how the person agreed, before the campaign, to be called to be sold something.
    /// </summary>
    public AgreementStrength? Agreed { get; init; }

    /// <summary>
    /// Gets a value indicating whether an agent who isn't on a call does it during the next one. Otherwise nothing happens.
    /// </summary>
    public bool WaitsForCall { get; init; }
}
