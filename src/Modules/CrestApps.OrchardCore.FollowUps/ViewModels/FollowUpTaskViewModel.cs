namespace CrestApps.OrchardCore.FollowUps.ViewModels;

/// <summary>
/// The Liquid fields of the follow-up workflow tasks; each task uses some of them.
/// </summary>
public class FollowUpTaskViewModel
{
    /// <summary>
    /// Gets or sets the kind of follow-up.
    /// </summary>
    public string FollowUpKind { get; set; }

    /// <summary>
    /// Gets or sets the kind of the record the follow-up is about.
    /// </summary>
    public string SubjectKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the follow-up is about.
    /// </summary>
    public string SubjectId { get; set; }

    /// <summary>
    /// Gets or sets the kind of the party the follow-up is for.
    /// </summary>
    public string RecipientKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the party the follow-up is for.
    /// </summary>
    public string RecipientId { get; set; }

    /// <summary>
    /// Gets or sets when the schedule starts.
    /// </summary>
    public string StartUtc { get; set; }

    /// <summary>
    /// Gets or sets a schedule that replaces the kind's.
    /// </summary>
    public string Schedule { get; set; }

    /// <summary>
    /// Gets or sets why the follow-up is canceled.
    /// </summary>
    public string Reason { get; set; }
}
