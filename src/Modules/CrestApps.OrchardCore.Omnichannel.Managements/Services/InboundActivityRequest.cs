namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// A finished inbound activity to log with its disposition.
/// </summary>
internal sealed class InboundActivityRequest
{
    /// <summary>
    /// Gets or sets the inbound subject content type; the only one is taken when none is given.
    /// </summary>
    public string SubjectContentType { get; set; }

    /// <summary>
    /// Gets or sets the disposition.
    /// </summary>
    public string DispositionId { get; set; }

    /// <summary>
    /// Gets or sets the notes about the outcome.
    /// </summary>
    public string Notes { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who logs it.
    /// </summary>
    public string ActorId { get; set; }

    /// <summary>
    /// Gets or sets the user name of the user who logs it.
    /// </summary>
    public string ActorUsername { get; set; }

    /// <summary>
    /// Gets or sets the display name of the user who logs it.
    /// </summary>
    public string ActorDisplayName { get; set; }
}
