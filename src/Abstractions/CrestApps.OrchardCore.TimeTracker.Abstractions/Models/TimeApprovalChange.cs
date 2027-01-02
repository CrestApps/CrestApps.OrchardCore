namespace CrestApps.OrchardCore.TimeTracker.Models;

/// <summary>
/// Something that happened to a time approval.
/// </summary>
public sealed class TimeApprovalChange
{
    /// <summary>
    /// Gets or sets when, in UTC.
    /// </summary>
    public DateTime Utc { get; set; }

    /// <summary>
    /// Gets or sets who.
    /// </summary>
    public string By { get; set; }

    /// <summary>
    /// Gets or sets what: one of <see cref="TimeApprovalActions"/>.
    /// </summary>
    public string Action { get; set; }

    /// <summary>
    /// Gets or sets a note, such as the reason of a recall.
    /// </summary>
    public string Note { get; set; }
}
