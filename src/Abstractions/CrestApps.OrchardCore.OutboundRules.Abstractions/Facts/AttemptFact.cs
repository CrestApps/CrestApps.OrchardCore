namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// One contact the carrier was asked to make.
/// </summary>
public sealed class AttemptFact
{
    /// <summary>
    /// Gets or sets when.
    /// </summary>
    public DateTime AtUtc { get; set; }

    /// <summary>
    /// Gets or sets the channel.
    /// </summary>
    public string Channel { get; set; }

    /// <summary>
    /// Gets or sets the purpose.
    /// </summary>
    public string Purpose { get; set; }

    /// <summary>
    /// Gets or sets what it was about.
    /// </summary>
    public string Topic { get; set; }
}
