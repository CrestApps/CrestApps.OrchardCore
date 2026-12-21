using CrestApps.OrchardCore.FollowUps.Models;

namespace CrestApps.OrchardCore.FollowUps.ViewModels;

/// <summary>
/// The page of a follow-up's record: the record and its follow-up timeline.
/// </summary>
public class FollowUpDisplayViewModel
{
    /// <summary>
    /// Gets or sets the follow-up the page was opened from.
    /// </summary>
    public FollowUp FollowUp { get; set; }

    /// <summary>
    /// Gets or sets the record's title.
    /// </summary>
    public string SubjectTitle { get; set; }

    /// <summary>
    /// Gets or sets the record's admin page, or <see langword="null"/>.
    /// </summary>
    public string SubjectUrl { get; set; }
}
