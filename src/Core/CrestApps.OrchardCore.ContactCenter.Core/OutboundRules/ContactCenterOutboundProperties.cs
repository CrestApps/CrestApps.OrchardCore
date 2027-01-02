namespace CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;

/// <summary>
/// Names what the dialer adds to a request for the campaign's own rules.
/// </summary>
public static class ContactCenterOutboundProperties
{
    /// <summary>
    /// The number of the attempt the call will be, counted from 1.
    /// </summary>
    public const string AttemptNumber = "attempt-number";

    /// <summary>
    /// Whether an agent is already held for the person who answers.
    /// </summary>
    public const string AgentIsWaiting = "agent-is-waiting";
}
