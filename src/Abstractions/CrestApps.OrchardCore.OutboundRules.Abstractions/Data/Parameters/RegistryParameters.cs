namespace CrestApps.OrchardCore.OutboundRules.Data.Parameters;

/// <summary>
/// The values of a rule of the family <see cref="OutboundRuleFamilies.Registry"/>.
/// </summary>
public sealed class RegistryParameters
{
    /// <summary>
    /// Gets or sets the country whose national registry has to be checked.
    /// </summary>
    public string Registry { get; set; }

    /// <summary>
    /// Gets or sets how many days old the copy may be.
    /// </summary>
    public int MaximumCopyDays { get; set; }

    /// <summary>
    /// Gets or sets the consents that exempt a listed number.
    /// </summary>
    public ConsentWaiver[] WaivedBy { get; set; } = [];
}
