namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// What is known about the number shown to the person.
/// </summary>
public sealed class CallerIdFact
{
    /// <summary>
    /// Gets or sets a value indicating whether the contact names a number. Otherwise the carrier shows its default.
    /// </summary>
    public bool IsGiven { get; set; }

    /// <summary>
    /// Gets or sets whose it is.
    /// </summary>
    public CallerIdOwnership Ownership { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether calling it back reaches the site.
    /// </summary>
    public bool CanBeCalledBack { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether any number list exists to check against. A site that keeps none can't
    /// tell whose a number is.
    /// </summary>
    public bool HasNumberList { get; set; }
}
