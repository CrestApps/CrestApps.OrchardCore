using CrestApps.Core.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Core.Models;

/// <summary>
/// What stays of an authorization after its time to be kept is over: that it existed, when it was in force and which text
/// was signed. It holds no name, address, text or payment method.
/// </summary>
public sealed class PaymentAuthorizationAuditEntry : CatalogItem
{
    /// <summary>
    /// Gets or sets the id the authorization had.
    /// </summary>
    public string AuthorizationId { get; set; }

    /// <summary>
    /// Gets or sets who paid.
    /// </summary>
    public PartyRef Payer { get; set; }

    /// <summary>
    /// Gets or sets the rail.
    /// </summary>
    public string Rail { get; set; }

    /// <summary>
    /// Gets or sets the state it ended in.
    /// </summary>
    public PaymentAuthorizationStatus Status { get; set; }

    /// <summary>
    /// Gets or sets the version of the text.
    /// </summary>
    public string TextVersion { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 of the text, so a copy the payer kept can still be compared.
    /// </summary>
    public string TextSha256 { get; set; }

    /// <summary>
    /// Gets or sets the signature request that held the evidence.
    /// </summary>
    public string SignatureRequestId { get; set; }

    /// <summary>
    /// Gets or sets how many charges were counted against it.
    /// </summary>
    public int ChargeCount { get; set; }

    /// <summary>
    /// Gets or sets when it was requested, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was signed, in UTC.
    /// </summary>
    public DateTime? GrantedUtc { get; set; }

    /// <summary>
    /// Gets or sets when it ended, in UTC.
    /// </summary>
    public DateTime? EndedUtc { get; set; }

    /// <summary>
    /// Gets or sets until when it was kept, in UTC.
    /// </summary>
    public DateTime? RetainUntilUtc { get; set; }

    /// <summary>
    /// Gets or sets when it was deleted, in UTC.
    /// </summary>
    public DateTime DeletedUtc { get; set; }
}
