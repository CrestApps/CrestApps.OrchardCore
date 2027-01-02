namespace CrestApps.OrchardCore.Telephony.Core.OutboundRules;

/// <summary>
/// Says what the call screeners of other modules answered.
/// </summary>
public sealed class CallScreenersFact
{
    /// <summary>
    /// The key of the fact.
    /// </summary>
    public const string Key = "call-screeners";

    /// <summary>
    /// Gets or sets whether every screener let the call pass.
    /// </summary>
    public bool IsAllowed { get; set; }

    /// <summary>
    /// Gets or sets the code of the screener that didn't.
    /// </summary>
    public string Reason { get; set; }
}
