namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// A request to call a telephone number.
/// </summary>
public sealed record CarrierDial
{
    /// <summary>
    /// Gets who is called: a customer, or a number a call is handed to.
    /// </summary>
    public LegKind Kind { get; init; } = LegKind.Customer;

    /// <summary>
    /// Gets the number.
    /// </summary>
    public required string Number { get; init; }

    /// <summary>
    /// Gets the number shown to the person.
    /// </summary>
    public string From { get; init; }

    /// <summary>
    /// Gets the id of the command. The same one a second time places no second call.
    /// </summary>
    public string CommandId { get; init; }

    /// <summary>
    /// Gets the decision of the outbound rules that allowed the call.
    /// </summary>
    public string DecisionId { get; init; }

    /// <summary>
    /// Gets the activity the call is for.
    /// </summary>
    public string ActivityId { get; init; }

    /// <summary>
    /// Gets a value indicating whether the carrier says who answered.
    /// </summary>
    public bool DetectsMachines { get; init; }

    /// <summary>
    /// Gets how long it may ring.
    /// </summary>
    public TimeSpan? RingLimit { get; init; }

    /// <summary>
    /// Gets what the application writes on the leg, and reads again in every message about it.
    /// </summary>
    public string ClientState { get; init; }
}
