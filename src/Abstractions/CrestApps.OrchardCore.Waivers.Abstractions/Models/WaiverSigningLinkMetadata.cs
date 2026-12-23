using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Waivers.Models;

/// <summary>
/// What a waiver's signature request keeps in its properties, so the signature it brings is recorded for the right
/// person and version: the document, the version the link was sent for, the person it is for and who the signer is to
/// them.
/// </summary>
public sealed class WaiverSigningLinkMetadata
{
    /// <summary>
    /// Gets or sets the id of the waiver document.
    /// </summary>
    public string DocumentId { get; set; }

    /// <summary>
    /// Gets or sets the number of the version the link was sent for.
    /// </summary>
    public int VersionNumber { get; set; }

    /// <summary>
    /// Gets or sets the person or record the signature is for.
    /// </summary>
    public PartyRef SignedFor { get; set; }

    /// <summary>
    /// Gets or sets the name of the person or record the signature is for.
    /// </summary>
    public string SignedForName { get; set; }

    /// <summary>
    /// Gets or sets who the signer is to them.
    /// </summary>
    public WaiverSignerRelationship Relationship { get; set; }
}
