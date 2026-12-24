namespace CrestApps.OrchardCore.Learning.Credentials.Models;

/// <summary>
/// How a credential names its recipient: an Open Badges 3.0 identity object with a salted SHA-256 hash of the
/// identifier, which is the e-mail address, the user id when the person has none, or an identifier the recipient resolver
/// supplied. The plain identifier is never stored in the award or the credential.
/// </summary>
public sealed class CredentialRecipientIdentity
{
    /// <summary>
    /// Gets or sets the identity type: <c>emailAddress</c>, <c>systemId</c> (the site's user id) or another Open Badges
    /// 3.0 identifier type.
    /// </summary>
    public string IdentityType { get; set; }

    /// <summary>
    /// Gets or sets the hash: <c>sha256$</c> and the lowercase hexadecimal SHA-256 of the identifier followed by the salt.
    /// </summary>
    public string IdentityHash { get; set; }

    /// <summary>
    /// Gets or sets the salt.
    /// </summary>
    public string Salt { get; set; }

    /// <summary>
    /// Gets or sets what the identifier is, as staff and the recipient read it, when the recipient resolver named the
    /// person by an identity other than their own e-mail address or user id (such as "Guardian's e-mail address"). It is
    /// never put in the credential.
    /// </summary>
    public string Description { get; set; }
}
