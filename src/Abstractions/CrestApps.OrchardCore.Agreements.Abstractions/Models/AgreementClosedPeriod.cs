namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// A period of an entitlement that is over, with the terms it had and how it stood when it closed. It never changes:
/// a later change of the agreement counts from the first period still open, and usage logged late for a closed period is
/// counted there too (<see cref="LateUsage"/>): after a renewal in its first open period, and without one in a late
/// adjustment (<see cref="AgreementLateAdjustment"/>). A billing feature bills a period once, by its <see cref="Id"/>.
/// </summary>
public sealed class AgreementClosedPeriod
{
    /// <summary>
    /// Gets or sets the id, the same however often the period is read: the agreement, the entitlement and the first day,
    /// such as <c>4x…:h1:2026-11-01</c>.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the entitlement.
    /// </summary>
    public string EntitlementId { get; set; }

    /// <summary>
    /// Gets or sets the entitlement's name when the period closed.
    /// </summary>
    public string EntitlementName { get; set; }

    /// <summary>
    /// Gets or sets what the entitlement gave. The amounts are in its unit: minutes for hours, money or incidents.
    /// </summary>
    public EntitlementKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the entitlement's place among the agreement's when the period closed: of two of a kind, the first is
    /// drawn first.
    /// </summary>
    public int Order { get; set; }

    /// <summary>
    /// Gets or sets what the entitlement was given for: the term, or each month, quarter or year.
    /// </summary>
    public EntitlementPeriod Period { get; set; }

    /// <summary>
    /// Gets or sets the first day.
    /// </summary>
    public DateOnly Start { get; set; }

    /// <summary>
    /// Gets or sets the last day.
    /// </summary>
    public DateOnly End { get; set; }

    /// <summary>
    /// Gets or sets the moment it started, in UTC, by the time zone the agreement had: usage is the period's when it
    /// starts from then until <see cref="EndUtc"/>, whatever the agreement's time zone became since.
    /// </summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>
    /// Gets or sets the moment it was over, in UTC: the start of the day after its last one, by the time zone the
    /// agreement had. The next period starts then.
    /// </summary>
    public DateTime? EndUtc { get; set; }

    /// <summary>
    /// Gets or sets what each entry of time was rounded up to, in minutes.
    /// </summary>
    public int RoundingMinutes { get; set; }

    /// <summary>
    /// Gets or sets what the period gave; <see langword="null"/> for unlimited work.
    /// </summary>
    public decimal? Allowance { get; set; }

    /// <summary>
    /// Gets or sets what earlier periods carried into it.
    /// </summary>
    public decimal CarriedIn { get; set; }

    /// <summary>
    /// Gets or sets what was used, with the late usage of earlier periods.
    /// </summary>
    public decimal Used { get; set; }

    /// <summary>
    /// Gets or sets what was used from the carried amounts.
    /// </summary>
    public decimal FromCarried { get; set; }

    /// <summary>
    /// Gets or sets what was used from the period's own allowance.
    /// </summary>
    public decimal FromAllowance { get; set; }

    /// <summary>
    /// Gets or sets what was used from purchases.
    /// </summary>
    public decimal FromPurchases { get; set; }

    /// <summary>
    /// Gets or sets what was used past everything the period had.
    /// </summary>
    public decimal Overage { get; set; }

    /// <summary>
    /// Gets or sets the price of an hour past what the entitlement gave, when it had one.
    /// </summary>
    public decimal? OverageRate { get; set; }

    /// <summary>
    /// Gets or sets the agreement's currency, for <see cref="OverageRate"/> and money amounts.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets what the period carried to the next one.
    /// </summary>
    public decimal CarriedOut { get; set; }

    /// <summary>
    /// Gets or sets what expired at its end.
    /// </summary>
    public decimal Expired { get; set; }

    /// <summary>
    /// Gets or sets what was left at its end, before anything expired.
    /// </summary>
    public decimal Left { get; set; }

    /// <summary>
    /// Gets or sets the usage of earlier closed periods that was logged after they closed and is counted in this one.
    /// </summary>
    public List<AgreementLateUsage> LateUsage { get; set; } = [];

    /// <summary>
    /// Gets or sets how much usage of this period's own days was logged after it closed and is counted in a later closed
    /// period.
    /// </summary>
    public decimal CountedLater { get; set; }

    /// <summary>
    /// Gets or sets each entry of usage the period counted, with the amount it counted: together they are
    /// <see cref="Used"/>, but for late usage of a period that kept no entries. An entry that started before the period is
    /// late usage of an earlier one. A later period counts only what an entry gained since, however it was moved. An entry
    /// with a negative amount is gone, or shorter: the same person logged the time again, for the same work and day, as another
    /// entry, which took that amount over. It is
    /// <see langword="null"/> for a period closed before its entries were kept, which compares only its total with the
    /// usage of its days, and for one that ended more than a year before the last closed one: late work isn't looked for
    /// that far back, so of such a period only entries that moved to a later one are kept.
    /// </summary>
    public List<AgreementCountedUsage> Counted { get; set; }

    /// <summary>
    /// Gets or sets the amounts the next period starts with, oldest first.
    /// </summary>
    public List<AgreementCarriedAmount> Carried { get; set; } = [];

    /// <summary>
    /// Gets or sets what was used of each purchase up to the end of the period, by purchase.
    /// </summary>
    public Dictionary<string, decimal> PurchasesUsed { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets when it was closed, in UTC.
    /// </summary>
    public DateTime ClosedUtc { get; set; }

    /// <summary>
    /// Gets or sets whether the period ended before the site kept the agreement, or before it closed periods. Observers
    /// are not told of such a period, so a billing feature never bills a past that was settled elsewhere.
    /// </summary>
    public bool IsHistory { get; set; }
}

/// <summary>
/// Usage logged after its period closed, counted in a later period.
/// </summary>
public sealed class AgreementLateUsage
{
    /// <summary>
    /// Gets or sets the closed period the usage is of.
    /// </summary>
    public string PeriodId { get; set; }

    /// <summary>
    /// Gets or sets the first day of that period.
    /// </summary>
    public DateOnly PeriodStart { get; set; }

    /// <summary>
    /// Gets or sets the amount, rounded as that period rounded it, in the entitlement's unit.
    /// </summary>
    public decimal Amount { get; set; }
}

/// <summary>
/// An entry of usage a closed period, or a late adjustment, counted.
/// </summary>
public sealed class AgreementCountedUsage
{
    /// <summary>
    /// Gets or sets the provider that reported it (<see cref="AgreementUsage.Source"/>).
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the entry's own id at its provider (<see cref="AgreementUsage.EntryId"/>), if it gave one.
    /// </summary>
    public string EntryId { get; set; }

    /// <summary>
    /// Gets or sets what the usage was spent on (<see cref="AgreementUsage.SourceRef"/>).
    /// </summary>
    public string SourceRef { get; set; }

    /// <summary>
    /// Gets or sets the person who did the work (<see cref="AgreementUsage.UserId"/>). An entry that is gone gives its
    /// amount only to one of the same person; one counted before this was kept has none and gives nothing.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets when the usage started, in UTC, as it was when it was counted.
    /// </summary>
    public DateTime StartUtc { get; set; }

    /// <summary>
    /// Gets or sets the amount counted, after rounding, in the entitlement's unit; negative for what another entry took
    /// over (<see cref="AgreementClosedPeriod.Counted"/>).
    /// </summary>
    public decimal Amount { get; set; }
}

/// <summary>
/// Usage of a closed period that was logged after the agreement's last period closed, when no renewal goes on to count
/// it. It never changes: usage logged later still gets an adjustment of its own. A billing feature bills its
/// <see cref="Overage"/> once, by its <see cref="Id"/>.
/// </summary>
public sealed class AgreementLateAdjustment
{
    /// <summary>
    /// Gets or sets the id: the period's, <c>late</c> and a number, such as <c>4x…:h1:2026-11-01:late:1</c>.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the closed period the usage is of. It can be one of an earlier version of the agreement.
    /// </summary>
    public string PeriodId { get; set; }

    /// <summary>
    /// Gets or sets the first day of that period.
    /// </summary>
    public DateOnly PeriodStart { get; set; }

    /// <summary>
    /// Gets or sets the last day of that period.
    /// </summary>
    public DateOnly PeriodEnd { get; set; }

    /// <summary>
    /// Gets or sets the entitlement.
    /// </summary>
    public string EntitlementId { get; set; }

    /// <summary>
    /// Gets or sets the entitlement's name when the period closed.
    /// </summary>
    public string EntitlementName { get; set; }

    /// <summary>
    /// Gets or sets what the entitlement gave, which says the unit of the amounts.
    /// </summary>
    public EntitlementKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the amount, rounded as that period rounded it: <see cref="Covered"/> and <see cref="Overage"/>.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the part covered by what the entitlement's last closed period had left; all of it for unlimited work.
    /// </summary>
    public decimal Covered { get; set; }

    /// <summary>
    /// Gets or sets the closed period that covered <see cref="Covered"/>.
    /// </summary>
    public string CoveredByPeriodId { get; set; }

    /// <summary>
    /// Gets or sets the part past everything the agreement gave.
    /// </summary>
    public decimal Overage { get; set; }

    /// <summary>
    /// Gets or sets the price of an hour past what the entitlement gave, when the period had one.
    /// </summary>
    public decimal? OverageRate { get; set; }

    /// <summary>
    /// Gets or sets the currency of <see cref="OverageRate"/> and money amounts.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the entries counted; <see langword="null"/> when the period didn't keep its own.
    /// </summary>
    public List<AgreementCountedUsage> Counted { get; set; }

    /// <summary>
    /// Gets or sets when it was recorded, in UTC.
    /// </summary>
    public DateTime RecordedUtc { get; set; }
}

/// <summary>
/// An unused amount a period carried over.
/// </summary>
public sealed class AgreementCarriedAmount
{
    /// <summary>
    /// Gets or sets what is left of it.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets how many more periods it can be used in, or <see langword="null"/> when it doesn't expire.
    /// </summary>
    public int? PeriodsLeft { get; set; }
}
