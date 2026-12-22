using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Waivers.SigningLinks;

/// <summary>
/// The page that sends a waiver to a person as a signing link.
/// </summary>
public class RequestWaiverSignatureViewModel
{
    /// <summary>
    /// Gets or sets the person or record the signature is for, as <c>Kind:Id</c>.
    /// </summary>
    public string SignedFor { get; set; }

    /// <summary>
    /// Gets or sets who the signer is to them.
    /// </summary>
    public WaiverSignerRelationship Relationship { get; set; }

    /// <summary>
    /// Gets or sets the full name of the person who signs.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets the e-mail address the link is sent to.
    /// </summary>
    public string SignerEmail { get; set; }

    /// <summary>
    /// Gets or sets a note shown above the waiver on the signing page.
    /// </summary>
    public string Message { get; set; }

    /// <summary>
    /// Gets or sets the waiver document.
    /// </summary>
    [BindNever]
    public WaiverDocument Document { get; set; }

    /// <summary>
    /// Gets or sets the editor.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }
}
