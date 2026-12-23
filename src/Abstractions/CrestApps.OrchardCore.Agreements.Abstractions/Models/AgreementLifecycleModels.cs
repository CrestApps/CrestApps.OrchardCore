using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// How an agreement renews (plan M09 C): by hand or on its own at its end, with a price uplift.
/// </summary>
public sealed class AgreementRenewalPolicy
{
    /// <summary>
    /// Gets or sets whether the agreement renews on its own when it ends.
    /// </summary>
    public bool AutoRenew { get; set; }

    /// <summary>
    /// Gets or sets whether the agreement renews when the client signs a renewal proposal, made ahead of its end by a
    /// feature that carries it out (<see cref="AgreementRenewalOptions"/>). Never together with <see cref="AutoRenew"/>.
    /// </summary>
    public bool ByProposal { get; set; }

    /// <summary>
    /// Gets or sets the uplift applied to the recurring lines' prices on renewal, in percent.
    /// </summary>
    public decimal UpliftPercent { get; set; }

    /// <summary>
    /// Gets or sets how many months the renewed agreement runs; empty repeats the agreement's own length.
    /// </summary>
    public int? TermMonths { get; set; }
}

/// <summary>
/// A milestone of a fixed-price agreement: an amount that becomes billable on a day or when a project milestone is
/// achieved.
/// </summary>
public sealed class AgreementMilestone
{
    /// <summary>
    /// Gets or sets the milestone's id, unique within the agreement.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the amount, in the agreement's currency.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the day it becomes billable, when it is due by date.
    /// </summary>
    public DateOnly? DueDate { get; set; }

    /// <summary>
    /// Gets or sets the project milestone whose achievement makes it billable, as <c>Kind:Id</c>, when it is due by one.
    /// </summary>
    public string DueOn { get; set; }

    /// <summary>
    /// Gets or sets where it stands.
    /// </summary>
    public MilestoneStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the billable item made for it, once billable.
    /// </summary>
    public string BillableItemId { get; set; }
}

/// <summary>
/// Where a milestone stands.
/// </summary>
public enum MilestoneStatus
{
    /// <summary>Not due yet.</summary>
    Pending,

    /// <summary>Due: a billable item waits to be invoiced.</summary>
    Billable,

    /// <summary>Invoiced.</summary>
    Billed,
}

/// <summary>
/// A change made to an agreement after it was signed (plan M09 C): a versioned record of what changed and why. Usage
/// already counted never changes (D rule 8).
/// </summary>
public sealed class AgreementAmendment : CatalogItem
{
    /// <summary>
    /// Gets or sets the agreement.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the agreement's number, for lists.
    /// </summary>
    public string AgreementNumber { get; set; }

    /// <summary>
    /// Gets or sets the amendment's number within the agreement, from 1.
    /// </summary>
    public int Sequence { get; set; }

    /// <summary>
    /// Gets or sets the day the change takes effect.
    /// </summary>
    public DateOnly EffectiveDate { get; set; }

    /// <summary>
    /// Gets or sets why it was made.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets what changed, one line per change.
    /// </summary>
    public List<string> Changes { get; set; } = [];

    /// <summary>
    /// Gets or sets the agreement's terms before the change, as JSON.
    /// </summary>
    public string Before { get; set; }

    /// <summary>
    /// Gets or sets the agreement's terms after the change, as JSON.
    /// </summary>
    public string After { get; set; }

    /// <summary>
    /// Gets or sets who made it.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets that person's name.
    /// </summary>
    public string UserName { get; set; }

    /// <summary>
    /// Gets or sets when it was made, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
