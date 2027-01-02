namespace CrestApps.OrchardCore.OutboundRules.Facts;

/// <summary>
/// The limits a campaign has of its own, and how much of them is used.
/// </summary>
public sealed class CampaignAttemptsFact
{
    /// <summary>
    /// Gets or sets how many attempts were made.
    /// </summary>
    public int Made { get; set; }

    /// <summary>
    /// Gets or sets how many are allowed; <see langword="null"/> for any number.
    /// </summary>
    public int? Maximum { get; set; }

    /// <summary>
    /// Gets or sets when the pause after the last attempt is over.
    /// </summary>
    public DateTime? PauseEndsUtc { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the number is known not to be in service.
    /// </summary>
    public bool IsNotInService { get; set; }
}
