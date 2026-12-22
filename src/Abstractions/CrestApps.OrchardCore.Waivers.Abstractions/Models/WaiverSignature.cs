using CrestApps.Core.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Signatures.Models;

namespace CrestApps.OrchardCore.Waivers.Models;

/// <summary>
/// A signature of a waiver document: who signed, for whom (a guardian for a child, or the signer themself), which
/// version, when and how. A signature is never changed once given; a consent taken back is withdrawn, and the record
/// stays.
/// </summary>
public sealed class WaiverSignature : CatalogItem
{
    /// <summary>
    /// Gets or sets the id of the document signed.
    /// </summary>
    public string DocumentId { get; set; }

    /// <summary>
    /// Gets or sets the number of the version signed.
    /// </summary>
    public int VersionNumber { get; set; }

    /// <summary>
    /// Gets or sets the person the signature is for: the signer's own user party, or the party of someone in their care.
    /// </summary>
    public PartyRef SignedFor { get; set; }

    /// <summary>
    /// Gets or sets the full name of the person the signature is for, as it was when they signed.
    /// </summary>
    public string SignedForName { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who signed.
    /// </summary>
    public string SignerUserId { get; set; }

    /// <summary>
    /// Gets or sets the signer's full name, as they gave it.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets who the signer is to the person the signature is for.
    /// </summary>
    public WaiverSignerRelationship Relationship { get; set; }

    /// <summary>
    /// Gets or sets how it was signed: <see cref="WaiverSignatureMethods.Typed"/> or <see cref="WaiverSignatureMethods.Drawn"/>.
    /// </summary>
    public WaiverSignatureMethods Method { get; set; }

    /// <summary>
    /// Gets or sets the name the signer typed to sign, with <see cref="WaiverSignatureMethods.Typed"/>.
    /// </summary>
    public string TypedSignature { get; set; }

    /// <summary>
    /// Gets or sets the drawn signature as a PNG data URL, with <see cref="WaiverSignatureMethods.Drawn"/>.
    /// </summary>
    public string DrawnSignature { get; set; }

    /// <summary>
    /// Gets or sets when it was signed, in UTC.
    /// </summary>
    public DateTime SignedUtc { get; set; }

    /// <summary>
    /// Gets or sets the evidence of the signature, kept the way every signature is (Signatures): the SHA-256 of the
    /// text signed, the statement agreed to, the browser and the network address. <see langword="null"/> for a signature
    /// made before the evidence was kept; its other fields stay readable as they are.
    /// </summary>
    public AssentEvidence Evidence { get; set; }

    /// <summary>
    /// Gets or sets when it was withdrawn, in UTC, or <see langword="null"/> while it stands.
    /// </summary>
    public DateTime? WithdrawnUtc { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who withdrew it.
    /// </summary>
    public string WithdrawnByUserId { get; set; }

    /// <summary>
    /// Gets or sets why it was withdrawn.
    /// </summary>
    public string WithdrawnReason { get; set; }

    /// <summary>
    /// Gets whether it was signed for someone other than the signer.
    /// </summary>
    /// <returns><see langword="true"/> when a guardian signed for someone in their care.</returns>
    public bool IsOnBehalf()
        => Relationship != WaiverSignerRelationship.Self;
}
