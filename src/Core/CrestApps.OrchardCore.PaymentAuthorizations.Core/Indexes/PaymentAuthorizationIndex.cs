using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Indexes;

/// <summary>
/// Finds payment authorizations by payer, state and end.
/// </summary>
public sealed class PaymentAuthorizationIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the kind of the payer.
    /// </summary>
    public string PayerKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the payer.
    /// </summary>
    public string PayerId { get; set; }

    /// <summary>
    /// Gets or sets the name of the payer.
    /// </summary>
    public string PayerName { get; set; }

    /// <summary>
    /// Gets or sets the rail.
    /// </summary>
    public string Rail { get; set; }

    /// <summary>
    /// Gets or sets the last digits of the method.
    /// </summary>
    public string Last4 { get; set; }

    /// <summary>
    /// Gets or sets the name of the signer.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets the e-mail address of the signer, in lower case.
    /// </summary>
    public string SignerEmail { get; set; }

    /// <summary>
    /// Gets or sets the user who signs.
    /// </summary>
    public string SignerUserId { get; set; }

    /// <summary>
    /// Gets or sets the stored state, as its number.
    /// </summary>
    public int Status { get; set; }

    /// <summary>
    /// Gets or sets the last day as a day number, or <see cref="int.MaxValue"/> without one.
    /// </summary>
    public int EndDay { get; set; }

    /// <summary>
    /// Gets or sets until when it is kept, or the last day there is while it has no such time.
    /// </summary>
    public DateTime RetainUntilUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was requested, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }
}
