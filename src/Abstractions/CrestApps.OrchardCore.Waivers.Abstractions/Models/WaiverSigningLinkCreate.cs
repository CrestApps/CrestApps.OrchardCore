using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Waivers.Models;

/// <summary>
/// A waiver to send to a person as a signing link.
/// </summary>
public sealed class WaiverSigningLinkCreate
{
    /// <summary>
    /// Gets or sets the id of the waiver document. The link is for its current version.
    /// </summary>
    public string DocumentId { get; set; }

    /// <summary>
    /// Gets or sets the person or record the signature is for.
    /// </summary>
    public PartyRef SignedFor { get; set; }

    /// <summary>
    /// Gets or sets who the signer is to them.
    /// </summary>
    public WaiverSignerRelationship Relationship { get; set; }

    /// <summary>
    /// Gets or sets the full name of the person who signs.
    /// </summary>
    public string SignerName { get; set; }

    /// <summary>
    /// Gets or sets the e-mail address of the person who signs.
    /// </summary>
    public string SignerEmail { get; set; }

    /// <summary>
    /// Gets or sets a note shown above the waiver on the signing page.
    /// </summary>
    public string Message { get; set; }

    /// <summary>
    /// Gets or sets whether to e-mail the link to the signer. A caller that shows the link itself, such as a page where the
    /// waiver is signed with something else, leaves it unset.
    /// </summary>
    public bool SendEmail { get; set; }

    /// <summary>
    /// Gets or sets how long the link works, or <see langword="null"/> for the time of the Signatures settings.
    /// </summary>
    public TimeSpan? Lifetime { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who sends it.
    /// </summary>
    public string RequestedByUserId { get; set; }

    /// <summary>
    /// Gets or sets the name of the user who sends it.
    /// </summary>
    public string RequestedByName { get; set; }
}
