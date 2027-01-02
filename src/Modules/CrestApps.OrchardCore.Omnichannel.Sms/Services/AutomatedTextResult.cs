using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.Omnichannel.Sms.Services;

/// <summary>
/// What came of a text an automated conversation sent.
/// </summary>
public sealed class AutomatedTextResult
{
    /// <summary>
    /// Gets what the outbound rules decided.
    /// </summary>
    public required OutboundDecision Decision { get; init; }

    /// <summary>
    /// Gets a value indicating whether the provider accepted the text.
    /// </summary>
    public bool Succeeded { get; init; }

    /// <summary>
    /// Gets the text as the person read it.
    /// </summary>
    public string Body { get; init; }

    /// <summary>
    /// Gets why the outbound rules refused the text, in words.
    /// </summary>
    public string Reason { get; init; }

    /// <summary>
    /// Gets a value indicating whether the text left before, by a run that stopped before it could say so.
    /// </summary>
    public bool WasSentBefore => Decision.ReasonCode == OutboundReasonCodes.AttemptAlreadyUsed;

    /// <summary>
    /// Gets a value indicating whether the outbound rules refused the text.
    /// </summary>
    public bool IsRefused => !Decision.IsAllowed && !WasSentBefore;
}
