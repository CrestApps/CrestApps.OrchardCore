using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// An agreement with an account, such as a support contract or a maintenance contract: its period, where it stands and
/// the hours it covers. Other modules keep their own terms in its <c>Properties</c> (Work Orders' visits, the service
/// level of tickets) and add their editors through display drivers.
/// </summary>
public sealed class Agreement : CatalogItem
{
    /// <summary>
    /// Gets or sets the number, such as SA-00042, from a locked sequence.
    /// </summary>
    public string Number { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets where it stands.
    /// </summary>
    public AgreementStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the account it is with.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets its first day.
    /// </summary>
    public DateOnly StartDate { get; set; }

    /// <summary>
    /// Gets or sets its last day, or <see langword="null"/> when it runs until it is canceled.
    /// </summary>
    public DateOnly? EndDate { get; set; }

    /// <summary>
    /// Gets or sets the time zone its days and months are counted in.
    /// </summary>
    public string TimeZoneId { get; set; }

    /// <summary>
    /// Gets or sets the hours of work it covers.
    /// </summary>
    public AgreementHours Hours { get; set; } = new();

    /// <summary>
    /// Gets or sets how many days before its end observers are told it is about to end.
    /// </summary>
    public int ExpiringNoticeDays { get; set; } = 30;

    /// <summary>
    /// Gets or sets when observers were told it is about to end, in UTC, so they are told once.
    /// </summary>
    public DateTime? ExpiringNotifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets the shares of the hours, in percent, observers were told about in the current period, and the start
    /// of that period, so each share is told once a period.
    /// </summary>
    public AgreementHoursWarnings HoursWarnings { get; set; } = new();

    /// <summary>
    /// Gets or sets notes for the people who work under it.
    /// </summary>
    public string Notes { get; set; }

    /// <summary>
    /// Gets or sets what the agreement gives: hours, money, incidents or unlimited work, each with its period, rollover
    /// and purchases. When it is empty, the agreement's earlier <see cref="Hours"/> are read as one Hours entitlement.
    /// </summary>
    public List<AgreementEntitlement> Entitlements { get; set; } = [];

    /// <summary>
    /// Gets or sets the agreement kind, one registered with <c>AddAgreementKind</c> (such as
    /// <see cref="AgreementKinds.Retainer"/>); empty for an agreement made before kinds.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the agreement type it was made from, if any.
    /// </summary>
    public string TypeId { get; set; }

    /// <summary>
    /// Gets or sets the currency of its money entitlements and recurring lines, such as USD.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the rules of the work the agreement covers or leaves out (plan M09 C). Until the
    /// rules written from the terms other modules keep on agreements (such as Tickets' ticket terms) are verified, those
    /// terms are read instead; from then on an agreement without rules covers nothing.
    /// </summary>
    public List<CoverageRule> CoverageRules { get; set; } = [];

    /// <summary>
    /// Gets or sets whether it is the account's default agreement: it wins ties of specificity and start date, and never
    /// covers work its rules don't.
    /// </summary>
    public bool IsAccountDefault { get; set; }

    /// <summary>
    /// Gets or sets the recurring lines billed each period (plan M09 C).
    /// </summary>
    public List<AgreementAddition> Additions { get; set; } = [];

    /// <summary>
    /// Gets or sets the agreement's version: 1, then one more for each renewal.
    /// </summary>
    public int VersionNumber { get; set; } = 1;

    /// <summary>
    /// Gets or sets the earlier version this one renewed, if any.
    /// </summary>
    public string ParentAgreementId { get; set; }

    /// <summary>
    /// Gets or sets the version that renewed this one, if any.
    /// </summary>
    public string RenewedById { get; set; }

    /// <summary>
    /// Gets or sets when it was signed, in UTC.
    /// </summary>
    public DateTime? SignedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was cancelled, in UTC: the end of its recurring revenue. <see cref="EndDate"/> keeps the
    /// last day it was agreed to run.
    /// </summary>
    public DateTime? CanceledUtc { get; set; }

    /// <summary>
    /// Gets or sets how it renews.
    /// </summary>
    public AgreementRenewalPolicy RenewalPolicy { get; set; } = new();

    /// <summary>
    /// Gets or sets the milestones of a fixed-price agreement.
    /// </summary>
    public List<AgreementMilestone> Milestones { get; set; } = [];

    /// <summary>
    /// Gets or sets the 80% and 100% notices sent for each entitlement's current period, by entitlement.
    /// </summary>
    public Dictionary<string, AgreementHoursWarnings> EntitlementWarnings { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the times it was suspended, the earliest first.
    /// </summary>
    public List<AgreementSuspension> Suspensions { get; set; } = [];

    /// <summary>
    /// Gets or sets the periods of its entitlements that are over, as they closed. A closed period never changes:
    /// a change of the agreement counts from the first period still open.
    /// </summary>
    public List<AgreementClosedPeriod> ClosedPeriods { get; set; } = [];

    /// <summary>
    /// Gets or sets whether it is past its end, suspended or not, and its last periods are closed, so there is nothing left
    /// to close.
    /// </summary>
    public bool PeriodsSettled { get; set; }

    /// <summary>
    /// Gets or sets the last day usage logged late for its closed periods is still looked for, once it ended and its
    /// periods are closed; <see langword="null"/> otherwise.
    /// </summary>
    public DateOnly? LateWorkUntil { get; set; }

    /// <summary>
    /// Gets or sets the usage logged after its last period closed that no renewal counts, the earliest record first.
    /// </summary>
    public List<AgreementLateAdjustment> LateAdjustments { get; set; } = [];

    /// <summary>
    /// Gets or sets when it was made, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it last changed, in UTC.
    /// </summary>
    public DateTime? ModifiedUtc { get; set; }

    /// <summary>
    /// Gets whether it is in force on a day.
    /// </summary>
    /// <param name="date">The day.</param>
    /// <returns>Whether it is active and the day is in its period.</returns>
    public bool IsInForceOn(DateOnly date)
        => Status == AgreementStatus.Active && date >= StartDate && (EndDate is null || date <= EndDate);
}
