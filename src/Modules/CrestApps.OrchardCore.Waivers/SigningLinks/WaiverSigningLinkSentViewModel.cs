using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Waivers.Models;

namespace CrestApps.OrchardCore.Waivers.SigningLinks;

/// <summary>
/// The page shown once after a signing link is made without an e-mail address: the link to copy and send.
/// </summary>
public class WaiverSigningLinkSentViewModel
{
    /// <summary>
    /// Gets or sets the waiver document.
    /// </summary>
    public WaiverDocument Document { get; set; }

    /// <summary>
    /// Gets or sets the signature request.
    /// </summary>
    public SignatureRequest Request { get; set; }

    /// <summary>
    /// Gets or sets the signing link.
    /// </summary>
    public string SignUrl { get; set; }
}
