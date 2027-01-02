namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// What would happen if the number were contacted now.
/// </summary>
public class OutboundNumberAnswerViewModel
{
    /// <summary>
    /// Gets or sets the number, the way people read it.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets why the contact would be refused or has to wait.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the first moment every rule allows the contact, if there is one.
    /// </summary>
    public DateTime? FirstAllowedUtc { get; set; }

    /// <summary>
    /// Gets or sets the time zones the person can be in.
    /// </summary>
    public IReadOnlyList<string> TimeZoneIds { get; set; } = [];

    /// <summary>
    /// Gets or sets what each rule says.
    /// </summary>
    public OutboundDecisionResultsViewModel Results { get; set; }
}
