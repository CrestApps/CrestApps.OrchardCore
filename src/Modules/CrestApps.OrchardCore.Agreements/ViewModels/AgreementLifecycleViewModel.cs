using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Agreements.ViewModels;

/// <summary>
/// The Lifecycle card of the agreement editor.
/// </summary>
public class AgreementLifecycleViewModel
{
    /// <summary>Gets or sets whether the agreement renews on its own.</summary>
    public bool AutoRenew { get; set; }

    /// <summary>Gets or sets the uplift on renewal, in percent.</summary>
    public decimal UpliftPercent { get; set; }

    /// <summary>Gets or sets how many months a renewal runs.</summary>
    public int? RenewalTermMonths { get; set; }

    /// <summary>Gets or sets the milestones; the editor adds new ones from a template row.</summary>
    public List<MilestoneRowViewModel> Milestones { get; set; } = [];

    /// <summary>Gets or sets why the agreement is changed; empty when nothing is said.</summary>
    public string AmendmentReason { get; set; }

    /// <summary>Gets or sets the day the change takes effect, today or before; empty for today.</summary>
    public DateOnly? AmendmentDate { get; set; }

    /// <summary>
    /// Gets or sets whether a change of the agreement is an amendment: it was active.
    /// </summary>
    [BindNever]
    public bool CanAmend { get; set; }

    /// <summary>Gets or sets the agreement's day, the last one a change may take effect on.</summary>
    [BindNever]
    public DateOnly Today { get; set; }

    /// <summary>
    /// Gets or sets the keys the milestones were posted under, when the page comes back after a refused save, so each
    /// is drawn under its own key (<see cref="AgreementRepeaterRows.KeyOf"/>).
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> MilestoneKeys { get; set; } = [];

    /// <summary>Gets or sets the agreement; empty for a new one.</summary>
    [BindNever]
    public string AgreementId { get; set; }

    /// <summary>Gets or sets the state.</summary>
    [BindNever]
    public AgreementStatus Status { get; set; }

    /// <summary>Gets or sets the version.</summary>
    [BindNever]
    public int VersionNumber { get; set; }

    /// <summary>
    /// Gets or sets whether the milestones are shown: a feature bills them, or the agreement has some.
    /// </summary>
    [BindNever]
    public bool ShowMilestones { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the person may see prices.
    /// </summary>
    [BindNever]
    public bool ShowMoney { get; set; }

    /// <summary>Gets or sets the currency of the milestones' amounts; empty when the agreement has none.</summary>
    [BindNever]
    public string Currency { get; set; }

    /// <summary>Gets or sets the earlier version.</summary>
    [BindNever]
    public string ParentAgreementId { get; set; }

    /// <summary>Gets or sets the version that renewed it.</summary>
    [BindNever]
    public string RenewedById { get; set; }

    /// <summary>
    /// Gets or sets the number of the renewal that canceling the agreement cancels too, as it hasn't started; empty when
    /// there is none.
    /// </summary>
    [BindNever]
    public string RenewalCanceledToo { get; set; }

    /// <summary>
    /// Gets or sets the number of the agreement that no longer renews on its own when this one is canceled, as it is that
    /// one's renewal and hasn't started; empty when there is none.
    /// </summary>
    [BindNever]
    public string NoLongerRenews { get; set; }

    /// <summary>Gets or sets the moves the state allows.</summary>
    [BindNever]
    public IReadOnlyList<AgreementAction> Actions { get; set; } = [];

    /// <summary>Gets or sets whether the user may renew it now.</summary>
    [BindNever]
    public bool CanRenew { get; set; }

    [BindNever]
    public bool CanPickProjectMilestones { get; set; }

    /// <summary>Gets or sets the amendments, the latest first.</summary>
    [BindNever]
    public IReadOnlyList<AgreementAmendment> Amendments { get; set; } = [];

    /// <summary>
    /// Gets or sets what each amendment changed, by its id, in the words the reader may see.
    /// </summary>
    [BindNever]
    public IReadOnlyDictionary<string, IReadOnlyList<string>> AmendmentChanges { get; set; } = new Dictionary<string, IReadOnlyList<string>>();
}

/// <summary>
/// A milestone in the editor.
/// </summary>
public class MilestoneRowViewModel
{
    /// <summary>Gets or sets the milestone's id.</summary>
    public string Id { get; set; }

    /// <summary>Gets or sets whether the row adds a milestone.</summary>
    public bool IsNew { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the amount.</summary>
    public decimal Amount { get; set; }

    /// <summary>Gets or sets the day it becomes billable.</summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>Gets or sets the project milestone it waits for, as Kind:Id.</summary>
    public string DueOn { get; set; }

    /// <summary>Gets or sets where it stands.</summary>
    [BindNever]
    public MilestoneStatus Status { get; set; }

    /// <summary>Gets or sets whether to remove it.</summary>
    public bool Remove { get; set; }
}
