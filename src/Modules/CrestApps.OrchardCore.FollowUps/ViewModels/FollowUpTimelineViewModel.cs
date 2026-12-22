using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.FollowUps.ViewModels;

/// <summary>
/// The follow-up timeline of one record.
/// </summary>
public class FollowUpTimelineViewModel
{
    /// <summary>
    /// Gets or sets the record.
    /// </summary>
    public RecordRef Subject { get; set; }

    /// <summary>
    /// Gets or sets the record's follow-ups, newest first.
    /// </summary>
    public IList<FollowUpTimelineEntry> Entries { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the reader may pause and resume follow-ups.
    /// </summary>
    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets whether the reader may cancel follow-ups.
    /// </summary>
    public bool CanCancel { get; set; }

    /// <summary>
    /// Gets or sets whether the record was deleted, so that only the follow-ups' steps are shown.
    /// </summary>
    public bool RecordDeleted { get; set; }

    /// <summary>
    /// Gets or sets the page to come back to after an action.
    /// </summary>
    public string ReturnUrl { get; set; }

    /// <summary>
    /// Gets or sets whether a card is shown even when the record has no follow-ups.
    /// </summary>
    public bool ShowEmpty { get; set; }
}
