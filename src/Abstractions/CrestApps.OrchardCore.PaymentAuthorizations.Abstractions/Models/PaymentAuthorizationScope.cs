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
    /// Gets or sets the name of the record or the kind of record covered, as it was when the authorization was requested.
    /// The service writes it, for the text and the pages; a value a caller sets is replaced.
    /// </summary>
    public string SourceName { get; set; }

    /// <summary>
    /// Gets or sets extra wording that explains the payments to the payer, such as "invoices for your support plan". It is
    /// shown after what the authorization really covers and never changes which charges match.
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
