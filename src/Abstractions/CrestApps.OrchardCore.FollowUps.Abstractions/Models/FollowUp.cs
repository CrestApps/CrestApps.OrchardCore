using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.FollowUps.Models;

/// <summary>
/// The follow-up of one record by one kind, such as the reminders of an unsigned proposal: its steps, each due a set
/// time after the anchor, and their send-once log. It is its own item on the leased work queue: it is claimed when its
/// next step is due, the step is sent once, and it waits again for the step after.
/// </summary>
public sealed class FollowUp : CatalogItem, ILeasedWorkItem, IModifiedUtcAwareModel
{
    /// <summary>
    /// Gets or sets the kind's name, as its module registered it.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the record the follow-up is about, such as a proposal.
    /// </summary>
    public RecordRef Subject { get; set; }

    /// <summary>
    /// Gets or sets who the follow-up is for, such as the proposal's customer, or an empty reference when the kind's
    /// handler decides.
    /// </summary>
    public PartyRef Recipient { get; set; }

    /// <summary>
    /// Gets or sets the time the steps are counted from, in UTC, such as when the proposal was sent.
    /// </summary>
    public DateTime AnchorUtc { get; set; }

    /// <summary>
    /// Gets or sets where the follow-up is in its life.
    /// </summary>
    public FollowUpState State { get; set; }

    /// <summary>
    /// Gets or sets why the follow-up was canceled or paused, when someone said.
    /// </summary>
    public string StateReason { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who last paused, resumed or canceled the follow-up, or <see langword="null"/> when
    /// code did.
    /// </summary>
    public string StateChangedBy { get; set; }

    /// <summary>
    /// Gets or sets the steps, in the order they are due.
    /// </summary>
    public IList<FollowUpStep> Steps { get; set; } = [];

    /// <summary>
    /// Gets or sets values the scheduling module gives the kind's handler and workflows, such as the proposal number.
    /// </summary>
    public IDictionary<string, string> Data { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the id of the user who scheduled the follow-up, or <see langword="null"/> when code did.
    /// </summary>
    public string CreatedBy { get; set; }

    /// <summary>
    /// Gets or sets when the follow-up was scheduled, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the follow-up's place among those of the same kind and record: the one with the highest stands for the
    /// record. The follow-up service sets it once, when it schedules the follow-up. The times can't tell, since they are
    /// stored in whole seconds.
    /// </summary>
    public long Sequence { get; set; }

    /// <summary>
    /// Gets or sets when the follow-up last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the follow-up was paused, in UTC, while it is paused.
    /// </summary>
    public DateTime? PausedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the follow-up was completed or canceled, in UTC.
    /// </summary>
    public DateTime? ClosedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the personal data of the follow-up was erased at someone's request, in UTC, or
    /// <see langword="null"/>.
    /// </summary>
    public DateTime? ErasedUtc { get; set; }

    /// <summary>
    /// Gets or sets the ids of the last pauses, resumes and cancellations that were applied, so that none is applied
    /// twice. The follow-up service keeps it.
    /// </summary>
    public IList<string> AppliedChangeIds { get; set; } = [];

    /// <inheritdoc/>
    public LeasedWorkItemStatus Status { get; set; }

    /// <inheritdoc/>
    public string OwnerToken { get; set; }

    /// <inheritdoc/>
    public long FenceToken { get; set; }

    /// <inheritdoc/>
    public int AttemptCount { get; set; }

    /// <inheritdoc/>
    public DateTime NextAttemptUtc { get; set; }

    /// <inheritdoc/>
    public string LastError { get; set; }

    /// <summary>
    /// Gets whether steps may still be sent: the follow-up is active or paused.
    /// </summary>
    public bool IsOpen
        => State is FollowUpState.Active or FollowUpState.Paused;

    /// <summary>
    /// Gets the first step that is still scheduled, or <see langword="null"/> when none is.
    /// </summary>
    /// <returns>The step.</returns>
    public FollowUpStep GetNextStep()
        => Steps?.Where(step => step.Status == FollowUpStepStatus.Scheduled).OrderBy(step => step.Number).FirstOrDefault();
}
