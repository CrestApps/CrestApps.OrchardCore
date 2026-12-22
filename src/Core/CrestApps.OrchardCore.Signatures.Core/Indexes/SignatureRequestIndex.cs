using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Signatures.Core.Indexes;

/// <summary>
/// Indexes signature requests by the record they belong to, by status and by signer.
/// </summary>
public sealed class SignatureRequestIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the kind of the record the document belongs to.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record the document belongs to.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the stored status, as a number.
    /// </summary>
    public int Status { get; set; }

    /// <summary>
    /// Gets or sets the title of the document, for searching.
    /// </summary>
    public string DocumentTitle { get; set; }

    /// <summary>
    /// Gets or sets the signer's name, for searching.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets the signer's e-mail address, for searching.
    /// </summary>
    public string SignerEmail { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who signed or, before that, the user the request is for.
    /// </summary>
    public string SignerUserId { get; set; }

    /// <summary>
    /// Gets or sets the kind of the party the person signs as or for.
    /// </summary>
    public string SignerPartyKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the party the person signs as or for.
    /// </summary>
    public string SignerPartyId { get; set; }

    /// <summary>
    /// Gets or sets when the request was made, in UTC.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets when the link stops working, in UTC.
    /// </summary>
    public DateTime ExpiresUtc { get; set; }
}
