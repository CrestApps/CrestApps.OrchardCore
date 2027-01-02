namespace CrestApps.OrchardCore.OutboundRules.Data.Parameters;

/// <summary>
/// The values of a rule of the family <see cref="OutboundRuleFamilies.Hours"/>.
/// </summary>
public sealed class HoursParameters
{
    /// <summary>
    /// Gets or sets the hours a person may be contacted in. A day without one is closed.
    /// </summary>
    public HoursParametersWindow[] Windows { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether a legal holiday of the place is closed.
    /// </summary>
    public bool ClosedOnHolidays { get; set; }

    /// <summary>
    /// Gets or sets the consents that set the hours aside.
    /// </summary>
    public ConsentWaiver[] WaivedBy { get; set; } = [];
}
