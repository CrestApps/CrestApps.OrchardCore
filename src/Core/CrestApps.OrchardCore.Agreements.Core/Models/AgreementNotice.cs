using CrestApps.Core.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.WorkQueues;

namespace CrestApps.OrchardCore.Agreements.Core.Models;

/// <summary>
/// What an agreement's observers are told.
/// </summary>
public enum AgreementNoticeKind
{
    /// <summary>
    /// It was added.
    /// </summary>
    Created,

    /// <summary>
    /// It was saved with changes.
    /// </summary>
    Updated,

    /// <summary>
    /// It moved to another state.
    /// </summary>
    StatusChanged,

    /// <summary>
    /// It was renewed.
    /// </summary>
    Renewed,

    /// <summary>
    /// Its terms changed, with an amendment.
    /// </summary>
    Amended,

    /// <summary>
    /// It is about to end.
    /// </summary>
    Expiring,

    /// <summary>
    /// Its hours passed a share of what the period covers.
    /// </summary>
    HoursUsed,

    /// <summary>
    /// Another entitlement passed a share of what the period gives.
    /// </summary>
    ThresholdReached,

    /// <summary>
    /// An entitlement was topped up.
    /// </summary>
    ToppedUp,

    /// <summary>
    /// A top-up couldn't be charged.
    /// </summary>
    TopUpFailed,

    /// <summary>
    /// A period of an entitlement closed.
    /// </summary>
    PeriodClosed,

    /// <summary>
    /// Usage was logged for a closed period of an agreement that ended.
    /// </summary>
    LateUsage,

    /// <summary>
    /// A milestone became billable.
    /// </summary>
    MilestoneBillable,

    /// <summary>
    /// It was to renew on its own and couldn't, so it expired.
    /// </summary>
    RenewalFailed,
}

/// <summary>
/// A notice waiting for the observers. It is saved with the change it tells of, so a change that is saved is always told
/// and one that isn't never is.
/// </summary>
public sealed class AgreementNotice : CatalogItem, ILeasedWorkItem
{
    /// <summary>
    /// Gets or sets what it tells.
    /// </summary>
    public AgreementNoticeKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the agreement.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the renewal or the amendment it tells of.
    /// </summary>
    public string RelatedId { get; set; }

    /// <summary>
    /// Gets or sets the state the agreement left.
    /// </summary>
    public AgreementStatus From { get; set; }

    /// <summary>
    /// Gets or sets the state it moved to.
    /// </summary>
    public AgreementStatus To { get; set; }

    /// <summary>
    /// Gets or sets the share passed, in percent.
    /// </summary>
    public int Percent { get; set; }

    /// <summary>
    /// Gets or sets how the hours stood, without their entries.
    /// </summary>
    public AgreementBalanceSnapshot Balance { get; set; }

    /// <summary>
    /// Gets or sets the entitlement, as it was.
    /// </summary>
    public AgreementEntitlement Entitlement { get; set; }

    /// <summary>
    /// Gets or sets the purchase.
    /// </summary>
    public EntitlementPurchase Purchase { get; set; }

    /// <summary>
    /// Gets or sets the closed period.
    /// </summary>
    public AgreementClosedPeriod Period { get; set; }

    /// <summary>
    /// Gets or sets the late usage.
    /// </summary>
    public AgreementLateAdjustment LateAdjustment { get; set; }

    /// <summary>
    /// Gets or sets why a top-up or a renewal failed.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets the observers that heard it, so a notice tried again reaches only the others.
    /// </summary>
    public List<string> ToldTo { get; set; } = [];

    /// <summary>
    /// Gets or sets when it happened, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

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
}
