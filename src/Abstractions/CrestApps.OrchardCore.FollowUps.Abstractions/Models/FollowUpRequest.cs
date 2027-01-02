using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.FollowUps.Models;

/// <summary>
/// What a module asks <c>IFollowUpService.ScheduleAsync</c> to follow up.
/// </summary>
public sealed class FollowUpRequest
{
    /// <summary>
    /// Gets or sets the kind's name, as its module registered it.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the record to follow up, such as a proposal. Written as <c>Kind:Id</c> it has at most
    /// <see cref="FollowUpsConstants.MaxSubjectLength"/> characters.
    /// </summary>
    public RecordRef Subject { get; set; }

    /// <summary>
    /// Gets or sets the time the steps are counted from, in UTC, such as when the proposal was sent.
    /// </summary>
    public DateTime AnchorUtc { get; set; }

    /// <summary>
    /// Gets or sets who the follow-up is for; optional. A request to export or erase a person's data finds their follow-ups by
    /// it, so set it when the follow-up is about writing to a person. Written as <c>Kind:Id</c> it has at most
    /// <see cref="FollowUpsConstants.MaxRecipientLength"/> characters.
    /// </summary>
    public PartyRef Recipient { get; set; }

    /// <summary>
    /// Gets or sets values the kind's handler and workflows read, such as the proposal number; optional.
    /// </summary>
    public IDictionary<string, string> Data { get; set; }

    /// <summary>
    /// Gets or sets the step offsets to use instead of the kind's schedule; optional. They are positive times, counted
    /// before the anchor for a kind whose steps come before it.
    /// </summary>
    public IList<TimeSpan> Offsets { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who asks, or <see langword="null"/> when code does.
    /// </summary>
    public string CreatedBy { get; set; }
}
