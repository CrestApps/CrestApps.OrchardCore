using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Models;

/// <summary>
/// What the payer allowed: for what, how much at most, how often and until when.
/// </summary>
public sealed class PaymentAuthorizationScope
{
    /// <summary>
    /// Gets or sets whether the authorization covers one record, a kind of record, or anything the payer owes.
    /// </summary>
    public PaymentAuthorizationSourceScope SourceScope { get; set; }

    /// <summary>
    /// Gets or sets the record covered, for <see cref="PaymentAuthorizationSourceScope.Record"/>.
    /// </summary>
    public RecordRef Source { get; set; }

    /// <summary>
    /// Gets or sets the kind of record covered, for <see cref="PaymentAuthorizationSourceScope.Kind"/>.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets how the text names what is covered, such as "agreement AG-1002".
    /// </summary>
    public string SourceDescription { get; set; }

    /// <summary>
    /// Gets or sets the most one charge may take.
    /// </summary>
    public decimal MaxAmount { get; set; }

    /// <summary>
    /// Gets or sets the currency of <see cref="MaxAmount"/>. A charge in another currency never matches.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets how often a charge is allowed.
    /// </summary>
    public PaymentAuthorizationFrequency Frequency { get; set; }

    /// <summary>
    /// Gets or sets how many charges one period allows.
    /// </summary>
    public int MaxChargesPerPeriod { get; set; } = 1;

    /// <summary>
    /// Gets or sets the first day a charge is allowed, in the site's time zone.
    /// </summary>
    public DateOnly StartDate { get; set; }

    /// <summary>
    /// Gets or sets the last day a charge is allowed, in the site's time zone, or <see langword="null"/> until it is
    /// revoked.
    /// </summary>
    public DateOnly? EndDate { get; set; }
}
