namespace CrestApps.OrchardCore.OutboundRules.Data.Parameters;

/// <summary>
/// The values of a rule of the family <see cref="OutboundRuleFamilies.CallerId"/>.
/// </summary>
public sealed class CallerIdParameters
{
    /// <summary>
    /// Gets or sets a value indicating whether calling the shown number back has to reach the site.
    /// </summary>
    public bool CanBeCalledBack { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a forwarded call may show the number of the original caller.
    /// </summary>
    public bool OriginalCallerAllowed { get; set; }
}
