namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// Whether the number went to somebody else since the person agreed.
/// </summary>
public sealed class ReassignedNumberFact
{
    /// <summary>
    /// Gets or sets the answer.
    /// </summary>
    public ReassignedNumberAnswer Answer { get; set; }

    /// <summary>
    /// Gets or sets the date of the consent the question was about.
    /// </summary>
    public DateOnly Since { get; set; }

    /// <summary>
    /// Gets or sets when the database was asked.
    /// </summary>
    public DateTime AskedUtc { get; set; }
}
