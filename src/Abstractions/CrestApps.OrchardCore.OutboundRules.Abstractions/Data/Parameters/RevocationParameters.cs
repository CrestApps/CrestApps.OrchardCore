namespace CrestApps.OrchardCore.OutboundRules.Data.Parameters;

/// <summary>
/// The values of a rule of the family <see cref="OutboundRuleFamilies.Revocation"/>.
/// </summary>
public sealed class RevocationParameters
{
    /// <summary>
    /// Gets or sets the channels a stop of this purpose reaches, whichever it came by; empty for the one it came by.
    /// </summary>
    public string[] Channels { get; set; } = [];

    /// <summary>
    /// Gets or sets how many working days there are to honor a stop. The platform honors it at once; the figure is
    /// shown to people.
    /// </summary>
    public int HonoredWithinBusinessDays { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether one text may confirm the stop.
    /// </summary>
    public bool OneConfirmationAllowed { get; set; }

    /// <summary>
    /// Gets or sets how long the stop has to be kept, in years; <see langword="null"/> without an end.
    /// </summary>
    public int? KeptYears { get; set; }
}
