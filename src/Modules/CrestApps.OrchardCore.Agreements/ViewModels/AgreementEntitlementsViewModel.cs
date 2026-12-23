using CrestApps.OrchardCore.Agreements.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Agreements.ViewModels;

/// <summary>
/// The Entitlements card of the agreement editor.
/// </summary>
public class AgreementEntitlementsViewModel
{
    /// <summary>
    /// Gets or sets what each entry of time is rounded up to, in minutes.
    /// </summary>
    public int RoundingMinutes { get; set; }

    /// <summary>
    /// Gets or sets the entitlements; the editor adds new ones from a template row.
    /// </summary>
    public List<EntitlementRowViewModel> Rows { get; set; } = [];

    /// <summary>
    /// Gets or sets the keys the rows were posted under, when the page comes back after a refused save, so each row is
    /// drawn under its own key (<see cref="AgreementRepeaterRows.KeyOf"/>).
    /// </summary>
    [BindNever]
    public IReadOnlyList<string> RowKeys { get; set; } = [];

    /// <summary>
    /// Gets or sets how each entitlement stands today.
    /// </summary>
    [BindNever]
    public IReadOnlyList<EntitlementBalance> Balances { get; set; } = [];

    /// <summary>
    /// Gets or sets the currency of the amounts of money; empty when the agreement has none.
    /// </summary>
    [BindNever]
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the last day work logged late for an agreement that ended is recorded; <see langword="null"/> when
    /// that day is over.
    /// </summary>
    [BindNever]
    public DateOnly? LateWorkUntil { get; set; }

    /// <summary>
    /// Gets or sets which terms a feature bills; the others are offered only where the agreement has them.
    /// </summary>
    [BindNever]
    public AgreementBillingOptions Billing { get; set; } = new();

    /// <summary>
    /// Gets or sets whether the entitlements are an agreement's, whose periods and purchases have dates, and not a type's.
    /// </summary>
    [BindNever]
    public bool HasDates { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the person may see prices.
    /// </summary>
    [BindNever]
    public bool ShowMoney { get; set; }
}

/// <summary>
/// An entitlement in the editor.
/// </summary>
public class EntitlementRowViewModel
{
    /// <summary>
    /// Gets or sets the entitlement's id; empty for a new one.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what it gives; empty leaves the row out.
    /// </summary>
    public EntitlementKind? Kind { get; set; }

    /// <summary>
    /// Gets or sets the amount: hours for Hours, money for Money, a count for Incidents.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the period.
    /// </summary>
    public EntitlementPeriod Period { get; set; } = EntitlementPeriod.Month;

    /// <summary>
    /// Gets or sets the first day it counts; empty is the agreement's first day.
    /// </summary>
    public DateOnly? From { get; set; }

    /// <summary>
    /// Gets or sets the rollover mode.
    /// </summary>
    public RolloverMode RolloverMode { get; set; }

    /// <summary>
    /// Gets or sets the most a period carries, in percent.
    /// </summary>
    public int? CapPercent { get; set; }

    /// <summary>
    /// Gets or sets after how many periods a carried amount expires.
    /// </summary>
    public int? ExpiresAfterPeriods { get; set; }

    /// <summary>
    /// Gets or sets whether a top-up is bought automatically.
    /// </summary>
    public bool TopUpEnabled { get; set; }

    /// <summary>
    /// Gets or sets the share used that triggers the top-up.
    /// </summary>
    public int TopUpThresholdPercent { get; set; } = 90;

    /// <summary>
    /// Gets or sets the amount a top-up buys, in the row's unit.
    /// </summary>
    public decimal TopUpAmount { get; set; }

    /// <summary>
    /// Gets or sets how many months a top-up stays valid.
    /// </summary>
    public int TopUpValidMonths { get; set; } = 1;

    /// <summary>
    /// Gets or sets the price of a top-up.
    /// </summary>
    public decimal TopUpPrice { get; set; }

    /// <summary>
    /// Gets or sets the price of an hour past what an Hours entitlement gives; empty bills no overage.
    /// </summary>
    public decimal? OverageRate { get; set; }

    /// <summary>
    /// Gets or sets the amount of a purchase to add, in the row's unit.
    /// </summary>
    public decimal? PurchaseAmount { get; set; }

    /// <summary>
    /// Gets or sets the first day of the purchase to add.
    /// </summary>
    public DateOnly? PurchaseFrom { get; set; }

    /// <summary>
    /// Gets or sets the last day of the purchase to add.
    /// </summary>
    public DateOnly? PurchaseTo { get; set; }

    /// <summary>
    /// Gets or sets whether to remove the entitlement.
    /// </summary>
    public bool Remove { get; set; }

    /// <summary>
    /// Gets or sets the purchases the entitlement has.
    /// </summary>
    [BindNever]
    public IReadOnlyList<EntitlementPurchase> Purchases { get; set; } = [];
}
