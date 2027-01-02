using CrestApps.OrchardCore.Omnichannel.Core.Models;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// The scheduled fields of an activity that has not been worked.
/// </summary>
internal sealed class ActivityScheduleFields
{
    /// <summary>
    /// Gets or sets the subject content type.
    /// </summary>
    public string SubjectContentType { get; set; }

    /// <summary>
    /// Gets or sets the id of the user the activity is assigned to.
    /// </summary>
    public string AssignedToUserId { get; set; }

    /// <summary>
    /// Gets or sets when the activity is due, in UTC.
    /// </summary>
    public DateTime? ScheduledUtc { get; set; }

    /// <summary>
    /// Gets or sets the instructions for whoever works it.
    /// </summary>
    public string Instructions { get; set; }

    /// <summary>
    /// Gets or sets the urgency.
    /// </summary>
    public ActivityUrgencyLevel UrgencyLevel { get; set; }
}
