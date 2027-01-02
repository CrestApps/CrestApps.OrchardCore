namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// The contacts already made to the person, on every number the site links to them. One the carrier refused to make
/// doesn't count; one with an unknown end does.
/// </summary>
public sealed class AttemptsFact
{
    /// <summary>
    /// Gets or sets from when they were counted.
    /// </summary>
    public DateTime SinceUtc { get; set; }

    /// <summary>
    /// Gets or sets the attempts, without the one that is decided about.
    /// </summary>
    public AttemptFact[] Attempts { get; set; } = [];
}
