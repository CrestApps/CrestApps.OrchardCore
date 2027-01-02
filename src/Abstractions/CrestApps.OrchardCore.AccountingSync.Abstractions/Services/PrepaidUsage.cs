namespace CrestApps.OrchardCore.AccountingSync.Services;

/// <summary>
/// The usage of one prepaid entitlement in one ended period, valued at what the customer prepaid for it.
/// </summary>
public sealed class PrepaidUsage
{
    /// <summary>
    /// Gets or sets the key of the usage, unique per entitlement and period, such as
    /// <c>{agreementId}:{entitlementId}:{periodStart}</c>.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the agreement's id.
    /// </summary>
    public string AgreementId { get; set; }

    /// <summary>
    /// Gets or sets the agreement's number.
    /// </summary>
    public string AgreementNumber { get; set; }

    /// <summary>
    /// Gets or sets the party billed for the agreement, such as <c>Account:{id}</c>.
    /// </summary>
    public string PartyId { get; set; }

    /// <summary>
    /// Gets or sets the entitlement's name.
    /// </summary>
    public string EntitlementName { get; set; }

    /// <summary>
    /// Gets or sets the first day of the period.
    /// </summary>
    public DateOnly PeriodStart { get; set; }

    /// <summary>
    /// Gets or sets the last day of the period.
    /// </summary>
    public DateOnly PeriodEnd { get; set; }

    /// <summary>
    /// Gets or sets the prepaid units used in the period (hours, incidents or money).
    /// </summary>
    public decimal Used { get; set; }

    /// <summary>
    /// Gets or sets the prepaid units that expired unused at the end of the period.
    /// </summary>
    public decimal Expired { get; set; }

    /// <summary>
    /// Gets or sets the unit of <see cref="Used"/> and <see cref="Expired"/>, such as <c>Hours</c>.
    /// </summary>
    public string Unit { get; set; }

    /// <summary>
    /// Gets or sets the currency of <see cref="Amount"/>.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the prepaid revenue the used and expired units stand for, to release from deferred revenue.
    /// </summary>
    public decimal Amount { get; set; }
}
