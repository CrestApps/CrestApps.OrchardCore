namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// How an entitlement stands: its periods up to the day asked, the one that holds the day, and its purchases.
/// </summary>
public sealed class EntitlementBalance
{
    /// <summary>
    /// Gets or sets the entitlement.
    /// </summary>
    public AgreementEntitlement Entitlement { get; set; }

    /// <summary>
    /// Gets or sets the period that holds the day asked, or <see langword="null"/> when the agreement has not started.
    /// </summary>
    public EntitlementPeriodBalance Current { get; set; }

    /// <summary>
    /// Gets or sets every period from the agreement's first through the one that holds the day.
    /// </summary>
    public IReadOnlyList<EntitlementPeriodBalance> Periods { get; set; } = [];

    /// <summary>
    /// Gets or sets the usage logged for closed periods after the agreement's last period closed that nothing counts yet: no
    /// renewal has the entitlement, and no late adjustment (<see cref="Agreement.LateAdjustments"/>) was recorded for it.
    /// </summary>
    public decimal LateUsage { get; set; }

    /// <summary>
    /// Gets or sets how each purchase stands as of the last day of the last period.
    /// </summary>
    public IReadOnlyList<EntitlementPurchaseBalance> Purchases { get; set; } = [];
}

/// <summary>
/// How an entitlement stands in one period. In every period <see cref="Used"/> equals
/// <see cref="FromCarried"/> + <see cref="FromAllowance"/> + <see cref="FromPurchases"/> + <see cref="Overage"/>.
/// </summary>
public sealed class EntitlementPeriodBalance
{
    /// <summary>
    /// Gets or sets the period's first day, clipped to the agreement's start.
    /// </summary>
    public DateOnly Start { get; set; }

    /// <summary>
    /// Gets or sets the period's last day, clipped to the agreement's end; <see langword="null"/> for an open block.
    /// </summary>
    public DateOnly? End { get; set; }

    /// <summary>
    /// Gets or sets the id of the closed period (<see cref="AgreementClosedPeriod.Id"/>) these figures were kept in, or
    /// <see langword="null"/> while the period is open.
    /// </summary>
    public string ClosedPeriodId { get; set; }

    /// <summary>
    /// Gets or sets what the period gives; <see langword="null"/> for an unlimited entitlement.
    /// </summary>
    public decimal? Allowance { get; set; }

    /// <summary>
    /// Gets or sets the carried amounts still available at the period's start, from every earlier period.
    /// </summary>
    public decimal CarriedIn { get; set; }

    /// <summary>
    /// Gets or sets the usage counted in the period, after rounding.
    /// </summary>
    public decimal Used { get; set; }

    /// <summary>
    /// Gets or sets the part of the usage drawn from carried amounts.
    /// </summary>
    public decimal FromCarried { get; set; }

    /// <summary>
    /// Gets or sets the part of the usage drawn from the period's allowance.
    /// </summary>
    public decimal FromAllowance { get; set; }

    /// <summary>
    /// Gets or sets the part of the usage drawn from purchases.
    /// </summary>
    public decimal FromPurchases { get; set; }

    /// <summary>
    /// Gets or sets the period's own unused allowance carried into the next period.
    /// </summary>
    public decimal CarriedOut { get; set; }

    /// <summary>
    /// Gets or sets the carried amounts that expire unused at the end of the period.
    /// </summary>
    public decimal Expired { get; set; }

    /// <summary>
    /// Gets or sets the usage beyond everything available: billable.
    /// </summary>
    public decimal Overage { get; set; }

    /// <summary>
    /// Gets or sets what is still available at the period's end: the allowance, carried amounts and purchases valid then.
    /// </summary>
    public decimal Left { get; set; }

    /// <summary>
    /// Gets or sets the entries counted in the period, in the order they were drawn.
    /// </summary>
    public IReadOnlyList<EntitlementEntryBalance> Entries { get; set; } = [];

    /// <summary>
    /// Gets what was available to the period: what it used within its means plus what is left.
    /// </summary>
    public decimal Available
        => FromCarried + FromAllowance + FromPurchases + Left;

    /// <summary>
    /// Gets the share of what was available that is used, 0 when nothing was available.
    /// </summary>
    public double UsedShare
        => Available <= 0 ? (Used > 0 ? 1 : 0) : (double)(Used / Available);
}

/// <summary>
/// How one entry of usage was drawn.
/// </summary>
public sealed class EntitlementEntryBalance
{
    /// <summary>
    /// Gets or sets the usage as its provider reported it.
    /// </summary>
    public AgreementUsage Usage { get; set; }

    /// <summary>
    /// Gets or sets the amount counted, after rounding.
    /// </summary>
    public decimal Counted { get; set; }

    /// <summary>
    /// Gets or sets the first day of the closed period the usage belongs to, when it was logged after that period closed
    /// and counts in this one instead; otherwise <see langword="null"/>.
    /// </summary>
    public DateOnly? LateForPeriod { get; set; }

    /// <summary>
    /// Gets or sets the part drawn from carried amounts.
    /// </summary>
    public decimal FromCarried { get; set; }

    /// <summary>
    /// Gets or sets the part drawn from the period's allowance.
    /// </summary>
    public decimal FromAllowance { get; set; }

    /// <summary>
    /// Gets or sets the part drawn from purchases.
    /// </summary>
    public decimal FromPurchases { get; set; }

    /// <summary>
    /// Gets or sets what each purchase gave, in the order drawn.
    /// </summary>
    public IReadOnlyList<(string PurchaseId, decimal Amount)> PurchaseDraws { get; set; } = [];

    /// <summary>
    /// Gets or sets the part beyond everything available.
    /// </summary>
    public decimal Overage { get; set; }
}

/// <summary>
/// How a purchase stands.
/// </summary>
/// <param name="PurchaseId">The purchase.</param>
/// <param name="Amount">The amount bought.</param>
/// <param name="Used">The amount used.</param>
/// <param name="Left">The amount still usable.</param>
/// <param name="Expired">The amount that expired unused.</param>
public sealed record EntitlementPurchaseBalance(string PurchaseId, decimal Amount, decimal Used, decimal Left, decimal Expired);
