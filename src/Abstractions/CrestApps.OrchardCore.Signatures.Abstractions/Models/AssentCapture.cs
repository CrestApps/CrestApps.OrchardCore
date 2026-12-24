using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// What a module knows when a person signs or agrees, turned into <see cref="AssentEvidence"/> by
/// <see cref="Services.IAssentEvidenceFactory"/>.
/// </summary>
public sealed class AssentCapture
{
    /// <summary>
    /// Gets or sets how the person gave their assent.
    /// </summary>
    public AssentMethod Method { get; set; }

    /// <summary>
    /// Gets or sets the signer's full name.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets the signer's e-mail address, when it is known.
    /// </summary>
    public string SignerEmail { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who signed, when the module knows that the user signed in is the signer.
    /// </summary>
    public string SignerUserId { get; set; }

    /// <summary>
    /// Gets or sets the id of the user signed in on the browser, when nothing says that they are the signer.
    /// </summary>
    public string OtherSignedInUserId { get; set; }

    /// <summary>
    /// Gets or sets the id of the staff member who records an assent given somewhere else (<see cref="AssentMethod.Recorded"/>).
    /// </summary>
    public string RecordedByUserId { get; set; }

    /// <summary>
    /// Gets or sets the party the signer signed as or for.
    /// </summary>
    public PartyRef SignerParty { get; set; }

    /// <summary>
    /// Gets or sets the title of the document.
    /// </summary>
    public string DocumentTitle { get; set; }

    /// <summary>
    /// Gets or sets the version of the document.
    /// </summary>
    public string DocumentVersion { get; set; }

    /// <summary>
    /// Gets or sets the exact text signed, hashed into <see cref="AssentEvidence.DocumentSha256"/>. Leave it empty when
    /// <see cref="DocumentSha256"/> is given.
    /// </summary>
    public string DocumentText { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 of the text signed, when it was computed before.
    /// </summary>
    public string DocumentSha256 { get; set; }

    /// <summary>
    /// Gets or sets whether the evidence keeps <see cref="DocumentText"/> itself, for a document nothing else keeps as it
    /// was signed, such as one built from fields that can change.
    /// </summary>
    public bool KeepDocumentText { get; set; }

    /// <summary>
    /// Gets or sets the format and version of <see cref="DocumentText"/>, when it is not the text the person read but a
    /// fixed form of what it said.
    /// </summary>
    public string DocumentFormat { get; set; }

    /// <summary>
    /// Gets or sets the consent text the person was shown, <see langword="null"/> for the site's, or an empty text when
    /// they were shown none.
    /// </summary>
    public string ConsentText { get; set; }

    /// <summary>
    /// Gets or sets the version of <see cref="ConsentText"/>.
    /// </summary>
    public int ConsentTextVersion { get; set; }

    /// <summary>
    /// Gets or sets the name the person typed to sign.
    /// </summary>
    public string TypedName { get; set; }

    /// <summary>
    /// Gets or sets the drawn signature as a PNG data URL.
    /// </summary>
    public string DrawnImage { get; set; }

    /// <summary>
    /// Gets or sets the network address of the request, as the request gave it.
    /// </summary>
    public string RemoteAddress { get; set; }

    /// <summary>
    /// Gets or sets the user agent of the request.
    /// </summary>
    public string UserAgent { get; set; }

    /// <summary>
    /// Gets or sets the id of the signature request signed through, when there is one.
    /// </summary>
    public string SignatureRequestId { get; set; }
}
