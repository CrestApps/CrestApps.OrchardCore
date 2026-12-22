using CrestApps.Core.Security;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// The evidence that a person signed or agreed to a document: how, who, when, exactly what (the document's version and
/// the SHA-256 of the text signed), the consent text they were shown, and the browser and network address it came from.
/// Every module that records a signature or an assent keeps this one record, so the evidence looks and reads the same
/// everywhere. It is never changed once recorded.
/// </summary>
public sealed class AssentEvidence
{
    /// <summary>
    /// Gets or sets how the person gave their assent.
    /// </summary>
    public AssentMethod Method { get; set; }

    /// <summary>
    /// Gets or sets the signer's full name, as they gave it.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets the signer's e-mail address, when it is known.
    /// </summary>
    public string SignerEmail { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who signed, when the signer was signed in as the user the document was meant for.
    /// </summary>
    public string SignerUserId { get; set; }

    /// <summary>
    /// Gets or sets the id of a user who was signed in on the browser when the document was signed, but whom nothing links
    /// to the signer, such as a colleague whose computer was used. It is a circumstance of the signature: never treat this
    /// user as the person who signed.
    /// </summary>
    public string OtherSignedInUserId { get; set; }

    /// <summary>
    /// Gets or sets the id of the staff member who recorded the assent, when it was given somewhere else (<see cref="AssentMethod.Recorded"/>).
    /// </summary>
    public string RecordedByUserId { get; set; }

    /// <summary>
    /// Gets or sets the party the signer signed as or for, such as their user, contact or account.
    /// </summary>
    public PartyRef SignerParty { get; set; }

    /// <summary>
    /// Gets or sets when the person signed, in UTC. Shown in the user's time zone.
    /// </summary>
    public DateTime SignedUtc { get; set; }

    /// <summary>
    /// Gets or sets the title of the document signed.
    /// </summary>
    public string DocumentTitle { get; set; }

    /// <summary>
    /// Gets or sets the version of the document signed, as its module names versions.
    /// </summary>
    public string DocumentVersion { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 of the exact text signed, as lowercase hexadecimal.
    /// </summary>
    public string DocumentSha256 { get; set; }

    /// <summary>
    /// Gets or sets the text the SHA-256 was taken of, when the evidence keeps it itself because nothing else keeps the
    /// document as it was signed. The text of a signature request and of a waiver's version is kept there instead.
    /// </summary>
    public string DocumentText { get; set; }

    /// <summary>
    /// Gets or sets the format and version of <see cref="DocumentText"/>, when it is not the text the person read but a
    /// fixed form of what it said, such as <c>estimate/1</c>.
    /// </summary>
    public string DocumentFormat { get; set; }

    /// <summary>
    /// Gets or sets the consent text the person was shown, such as the agreement to sign electronically, or
    /// <see langword="null"/> when they were shown none.
    /// </summary>
    public string ConsentText { get; set; }

    /// <summary>
    /// Gets or sets the version of the consent text the person was shown.
    /// </summary>
    public int ConsentTextVersion { get; set; }

    /// <summary>
    /// Gets or sets the name the person typed to sign, with <see cref="AssentMethod.Typed"/>.
    /// </summary>
    public string TypedName { get; set; }

    /// <summary>
    /// Gets or sets the drawn signature as a PNG data URL, with <see cref="AssentMethod.Drawn"/>.
    /// </summary>
    public string DrawnImage { get; set; }

    /// <summary>
    /// Gets or sets the user agent of the browser the person signed with.
    /// </summary>
    public string UserAgent { get; set; }

    /// <summary>
    /// Gets or sets the network address the person signed from, kept the way the Signatures settings say: hashed,
    /// encrypted, as it is, or not at all.
    /// </summary>
    public StoredRemoteAddress Address { get; set; }

    /// <summary>
    /// Gets or sets the id of the signature request the person signed through, when they signed through a link.
    /// </summary>
    public string SignatureRequestId { get; set; }
}
