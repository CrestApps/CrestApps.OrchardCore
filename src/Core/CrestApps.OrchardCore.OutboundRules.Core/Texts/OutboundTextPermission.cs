using CrestApps.OrchardCore.OutboundRules.Models;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.OutboundRules.Core.Texts;

/// <summary>
/// What the outbound rules said about one text.
/// </summary>
public sealed class OutboundTextPermission
{
    /// <summary>
    /// Gets the decision.
    /// </summary>
    public required OutboundDecision Decision { get; init; }

    /// <summary>
    /// Gets the permit, or <see langword="null"/> when the text may not be sent now.
    /// </summary>
    public OutboundPermit Permit { get; init; }

    /// <summary>
    /// Gets the text as it has to be sent: with the sender's name and the way to stop when the rules ask for them.
    /// </summary>
    public SmsMessage Message { get; init; }

    /// <summary>
    /// Gets why the text may not be sent, in the reader's language.
    /// </summary>
    public string Reason { get; init; }

    /// <summary>
    /// Gets a value indicating whether the text may be sent now.
    /// </summary>
    public bool IsAllowed => Permit is not null;
}
