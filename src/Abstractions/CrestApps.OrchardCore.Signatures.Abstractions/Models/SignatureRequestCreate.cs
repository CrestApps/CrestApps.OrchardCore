using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// What a module gives to ask a person to sign a document of one of its records.
/// </summary>
public sealed class SignatureRequestCreate
{
    /// <summary>
    /// Gets or sets the record the document belongs to; required.
    /// </summary>
    public RecordRef Owner { get; set; }

    /// <summary>
    /// Gets or sets the title of the document; required.
    /// </summary>
    public string DocumentTitle { get; set; }

    /// <summary>
    /// Gets or sets the version of the document, as the owner's module names versions.
    /// </summary>
    public string DocumentVersion { get; set; }

    /// <summary>
    /// Gets or sets the exact text to sign; required. HTML when <see cref="DocumentIsHtml"/> is set.
    /// </summary>
    public string DocumentText { get; set; }

    /// <summary>
    /// Gets or sets whether <see cref="DocumentText"/> is HTML. HTML is sanitized before it is kept and hashed.
    /// </summary>
    public bool DocumentIsHtml { get; set; }

    /// <summary>
    /// Gets or sets the person asked to sign; the name is required, and the e-mail address when the link is sent.
    /// </summary>
    public SignatureSigner Signer { get; set; } = new();

    /// <summary>
    /// Gets or sets the ways the person may sign. Every way when left empty.
    /// </summary>
    public AssentMethod Methods { get; set; }

    /// <summary>
    /// Gets or sets the consent text to show, or <see langword="null"/> for the site's (<see cref="SignatureSettings"/>).
    /// </summary>
    public string ConsentText { get; set; }

    /// <summary>
    /// Gets or sets the version of <see cref="ConsentText"/>, when it is given.
    /// </summary>
    public int ConsentTextVersion { get; set; }

    /// <summary>
    /// Gets or sets a note to the signer.
    /// </summary>
    public string Message { get; set; }

    /// <summary>
    /// Gets or sets how long the link works, or <see langword="null"/> for the site's
    /// <see cref="SignatureSettings.LinkLifetimeDays"/>.
    /// </summary>
    public TimeSpan? Lifetime { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who makes the request.
    /// </summary>
    public string RequestedByUserId { get; set; }

    /// <summary>
    /// Gets or sets the name of who makes the request.
    /// </summary>
    public string RequestedByName { get; set; }

    /// <summary>
    /// Gets or sets whether to e-mail the link to the signer.
    /// </summary>
    public bool SendEmail { get; set; }

    /// <summary>
    /// Gets or sets what the module that asks for the signature keeps on the request before it is saved, such as its
    /// own data in <see cref="SignatureRequest"/>'s properties (<c>Put</c>), which its <see cref="Services.ISignatureObserver"/>
    /// reads back when the document is signed. It must not change the text to sign.
    /// </summary>
    public Action<SignatureRequest> Initialize { get; set; }
}
