namespace CrestApps.OrchardCore.Agreements.Models;

/// <summary>
/// What an agreement gives in a period: hours, money, incidents or unlimited work, with what happens to what is left at
/// the end of a period (<see cref="Rollover"/>) and the amounts bought on top (<see cref="Purchases"/>). The balance is
/// computed from the usage providers when it is read; nothing is posted.
/// </summary>
public sealed class AgreementEntitlement
{
    /// <summary>
    /// Gets or sets the entitlement's id, unique within the agreement.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets a name people see, such as "Remote support hours"; empty uses the kind.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets what the entitlement gives.
    /// </summary>
    public EntitlementKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the amount each period gives, or the whole block for <see cref="EntitlementPeriod.Term"/>: minutes
    /// for <see cref="EntitlementKind.Hours"/>, an amount in the agreement's currency for
    /// <see cref="EntitlementKind.Money"/>, a count for <see cref="EntitlementKind.Incidents"/>; unused for
    /// <see cref="EntitlementKind.Unlimited"/>.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the period the amount is given for.
    /// </summary>
    public EntitlementPeriod Period { get; set; }

    /// <summary>
    /// Gets or sets the first day the entitlement counts, when it was added to an agreement already in force; empty is
    /// the agreement's first day. Work done before it is not drawn from the entitlement.
    /// </summary>
    public DateOnly? From { get; set; }

    /// <summary>
    /// Gets or sets what happens to an unused amount at the end of a period. Ignored for
    /// <see cref="EntitlementPeriod.Term"/> and <see cref="EntitlementKind.Unlimited"/>.
    /// </summary>
    public EntitlementRollover Rollover { get; set; } = new();

    /// <summary>
    /// Gets or sets the amounts bought on top (top-ups), each valid for a range of days.
    /// </summary>
    public List<EntitlementPurchase> Purchases { get; set; } = [];

    /// <summary>
    /// Gets or sets the automatic top-up: a purchase made when the period's use passes a share, if any.
    /// </summary>
    public EntitlementTopUp TopUp { get; set; }

    /// <summary>
    /// Gets or sets the price of an hour past what an Hours entitlement gives, in the agreement's currency; a
    /// billing feature for agreements bills the overage of each closed period at it. Empty bills none.
    /// </summary>
    public decimal? OverageRate { get; set; }
}

/// <summary>
/// What an entitlement gives.
/// </summary>
public enum EntitlementKind
{
    /// <summary>
    /// Minutes of work.
    /// </summary>
    Hours,

    /// <summary>
    /// An amount of money drawn by what is billed under the agreement, such as a retainer.
    /// </summary>
    Money,

    /// <summary>
    /// A number of incidents, such as tickets solved.
    /// </summary>
    Incidents,

    /// <summary>
    /// Any amount of work: covered with no balance.
    /// </summary>
    Unlimited,
}

/// <summary>
/// The period an entitlement's amount is given for. Months, quarters and years are calendar periods in the agreement's
/// time zone.
/// </summary>
public enum EntitlementPeriod
{
    /// <summary>
    /// Once, for the whole agreement (a block).
    /// </summary>
    Term,

    /// <summary>
    /// Each calendar month.
    /// </summary>
    Month,

    /// <summary>
    /// Each calendar quarter, starting in January, April, July and October.
    /// </summary>
    Quarter,

    /// <summary>
    /// Each calendar year.
    /// </summary>
    Year,
}

/// <summary>
/// What happens to an entitlement's unused amount at the end of a period.
/// </summary>
public sealed class EntitlementRollover
{
    /// <summary>
    /// Gets or sets the mode.
    /// </summary>
    public RolloverMode Mode { get; set; }

    /// <summary>
    /// Gets or sets, for <see cref="RolloverMode.CarryCapped"/>, the most a period carries, in percent of its allowance
    /// (1 to 100).
    /// </summary>
    public int? CapPercent { get; set; }

    /// <summary>
    /// Gets or sets how many periods after the one it came from a carried amount expires (1: usable in the next period
    /// only); empty means it never expires while the agreement runs.
    /// </summary>
    public int? ExpiresAfterPeriods { get; set; }
}

/// <summary>
/// What happens to an unused amount at the end of a period.
/// </summary>
public enum RolloverMode
{
    /// <summary>
    /// It expires.
    /// </summary>
    None,

    /// <summary>
    /// It carries into the next period as a carried amount that keeps its origin.
    /// </summary>
    Carry,

    /// <summary>
    /// As <see cref="Carry"/>, but at most <see cref="EntitlementRollover.CapPercent"/> of the period's allowance.
    /// </summary>
    CarryCapped,
}

/// <summary>
/// An amount bought on top of an entitlement (a top-up), valid for a range of days in the agreement's time zone.
/// Purchases never roll over.
/// </summary>
public sealed class EntitlementPurchase
{
    /// <summary>
    /// Gets or sets the purchase's id.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the amount bought, in the entitlement's unit.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the first day it can be used.
    /// </summary>
    public DateOnly From { get; set; }

    /// <summary>
    /// Gets or sets the last day it can be used.
    /// </summary>
    public DateOnly To { get; set; }

    /// <summary>
    /// Gets or sets a note, such as the reason it was bought.
    /// </summary>
    public string Note { get; set; }

    /// <summary>
    /// Gets or sets the key of the automatic top-up that bought it, so each threshold buys once a period.
    /// </summary>
    public string TopUpKey { get; set; }

    /// <summary>
    /// Gets or sets when it was bought, in UTC.
    /// </summary>
    public DateTime? CreatedUtc { get; set; }
}

/// <summary>
/// An automatic top-up: when a period's use of an entitlement passes a share of what the period gives, a purchase is
/// added once for that period.
/// </summary>
public sealed class EntitlementTopUp
{
    /// <summary>
    /// Gets or sets the share of the period's allowance used that triggers the top-up, in percent (1 to 100).
    /// </summary>
    public int ThresholdPercent { get; set; } = 90;

    /// <summary>
    /// Gets or sets the amount bought, in the entitlement's unit.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets how many months the amount stays valid from the day it is bought.
    /// </summary>
    public int ValidMonths { get; set; } = 1;

    /// <summary>
    /// Gets or sets the price of one top-up, in the agreement's currency, billed when it is bought.
    /// </summary>
    public decimal Price { get; set; }
}
