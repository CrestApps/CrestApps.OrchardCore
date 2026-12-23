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
    /// Gets or sets the party the person signs as or for, such as their contact or their organization's account. When it is a
    /// user, only that user counts as the signer, as with <see cref="UserId"/>.
    /// </summary>
    public PartyRef Party { get; set; }

    /// <summary>
    /// Gets the user the document is for: <see cref="UserId"/>, or the <see cref="Party"/> when that is a user, such as a
    /// member who signs their own waiver.
    /// </summary>
    /// <returns>The user's id, or <see langword="null"/> when no user is named.</returns>
    public string GetUserId()
        => !string.IsNullOrEmpty(UserId)
            ? UserId
            : Party.Kind == PartyKinds.User && !string.IsNullOrEmpty(Party.Id) ? Party.Id : null;
}
