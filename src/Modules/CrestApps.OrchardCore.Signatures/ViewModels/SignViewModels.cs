using CrestApps.OrchardCore.Signatures.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Signatures.ViewModels;

/// <summary>
/// The public signing page a signing link opens.
/// </summary>
public class SignPageViewModel
{
    /// <summary>
    /// Gets or sets the name of the link in the page's address, or <see langword="null"/> when no link is open.
    /// </summary>
    [BindNever]
    public string Link { get; set; }

    /// <summary>
    /// Gets or sets whether the link has to be opened from the e-mail again, because it was not opened in this browser, or
    /// too long ago.
    /// </summary>
    [BindNever]
    public bool MustOpenAgain { get; set; }

    /// <summary>
    /// Gets or sets the request, or <see langword="null"/> when the link is not valid.
    /// </summary>
    [BindNever]
    public SignatureRequest Request { get; set; }

    /// <summary>
    /// Gets or sets what the link opens.
    /// </summary>
    [BindNever]
    public SignatureLinkState State { get; set; }

    /// <summary>
    /// Gets or sets whether the person asked to see the page for another person ("Not you?").
    /// </summary>
    [BindNever]
    public bool NotMe { get; set; }

    /// <summary>
    /// Gets or sets whether a signed copy can be downloaded.
    /// </summary>
    [BindNever]
    public bool HasSignedCopy { get; set; }

    /// <summary>
    /// Gets or sets the signer's full name, as they confirm it.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets how the person signs.
    /// </summary>
    public AssentMethod Method { get; set; }

    /// <summary>
    /// Gets or sets the name typed to sign.
    /// </summary>
    public string TypedName { get; set; }

    /// <summary>
    /// Gets or sets the drawn signature as a PNG data URL.
    /// </summary>
    public string DrawnImage { get; set; }

    /// <summary>
    /// Gets or sets whether the person agrees to the document and the consent text.
    /// </summary>
    public bool Agree { get; set; }

    /// <summary>
    /// Gets or sets why the person declines.
    /// </summary>
    public string DeclineReason { get; set; }
}
