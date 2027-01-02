namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// The consents on record for the number and the person.
/// </summary>
public sealed class ConsentGrantsFact
{
    /// <summary>
    /// Gets or sets the consents, whatever their channel, purpose or state: a rule says which one is missing what.
    /// </summary>
    public ConsentGrantFact[] Grants { get; set; } = [];
}
