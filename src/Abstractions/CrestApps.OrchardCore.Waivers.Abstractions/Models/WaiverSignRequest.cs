using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Waivers.Models;

/// <summary>
/// A signature to record.
/// </summary>
public sealed class WaiverSignRequest
{
    /// <summary>
    /// Gets or sets the id of the document signed.
    /// </summary>
    public string DocumentId { get; set; }

    /// <summary>
    /// Gets or sets the number of the version the signer read. It must be the current version, so no one signs a text
    /// that changed while they read it.
    /// </summary>
    public int VersionNumber { get; set; }

    /// <summary>
    /// Gets or sets the person the signature is for. Leave it empty when the signer signs for themself; for someone in
    /// their care with no record of their own, use <see cref="WaiversConstants.DependentPartyKind"/> with an empty id to
    /// add them.
    /// </summary>
    public PartyRef SignedFor { get; set; }

    /// <summary>
    /// Gets or sets the full name of the person the signature is for, when it is someone in the signer's care.
    /// </summary>
    public string SignedForName { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who signs.
    /// </summary>
    public string SignerUserId { get; set; }

    /// <summary>
    /// Gets or sets the signer's full name.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets who the signer is to the person the signature is for.
    /// </summary>
    public WaiverSignerRelationship Relationship { get; set; }

    /// <summary>
    /// Gets or sets how it is signed.
    /// </summary>
    public WaiverSignatureMethods Method { get; set; }

    /// <summary>
    /// Gets or sets the name typed to sign, with <see cref="WaiverSignatureMethods.Typed"/>.
    /// </summary>
    public string TypedSignature { get; set; }

    /// <summary>
    /// Gets or sets the drawn signature as a PNG data URL, with <see cref="WaiverSignatureMethods.Drawn"/>.
    /// </summary>
    public string DrawnSignature { get; set; }
}
