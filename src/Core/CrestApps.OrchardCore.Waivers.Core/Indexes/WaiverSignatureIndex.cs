using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Waivers.Core.Indexes;

/// <summary>
/// Indexes waiver signatures by document, by the person they are for and by the signer.
/// </summary>
public sealed class WaiverSignatureIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the id of the document signed.
    /// </summary>
    public string WaiverId { get; set; }

    /// <summary>
    /// Gets or sets the kind of party the signature is for.
    /// </summary>
    public string PartyKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the party the signature is for.
    /// </summary>
    public string PartyId { get; set; }

    /// <summary>
    /// Gets or sets the name of the person the signature is for, for searching.
    /// </summary>
    public string SignedForName { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who signed.
    /// </summary>
    public string SignerUserId { get; set; }

    /// <summary>
    /// Gets or sets the signer's name, for searching.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets the number of the version signed.
    /// </summary>
    public int VersionNumber { get; set; }

    /// <summary>
    /// Gets or sets when it was signed, in UTC.
    /// </summary>
    public DateTime SignedUtc { get; set; }

    /// <summary>
    /// Gets or sets whether it was withdrawn.
    /// </summary>
    public bool IsWithdrawn { get; set; }
}
