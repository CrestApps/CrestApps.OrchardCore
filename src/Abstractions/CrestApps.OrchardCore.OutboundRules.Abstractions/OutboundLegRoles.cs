namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// The parts a leg can have in one attempt. A permit works once for each.
/// </summary>
public static class OutboundLegRoles
{
    /// <summary>
    /// The leg, or the text, that reaches the person the attempt is about.
    /// </summary>
    public const string Destination = "destination";

    /// <summary>
    /// A leg to an agent's telephone.
    /// </summary>
    public const string Agent = "agent";

    /// <summary>
    /// A leg to a supervisor's telephone.
    /// </summary>
    public const string Supervisor = "supervisor";

    /// <summary>
    /// A leg to the person a call is transferred to or who is consulted.
    /// </summary>
    public const string Transfer = "transfer";
}
