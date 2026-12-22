using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// The person a signature request asks to sign.
/// </summary>
public sealed class SignatureSigner
{
    /// <summary>
    /// Gets or sets the person's full name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the person's e-mail address, where the signing link is sent.
    /// </summary>
    public string Email { get; set; }

    /// <summary>
    /// Gets or sets the id of the person's user, when they have one. A different signed-in user can't sign the request.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets the party the person signs as or for, such as their contact or their organization's account.
    /// </summary>
    public PartyRef Party { get; set; }
}
