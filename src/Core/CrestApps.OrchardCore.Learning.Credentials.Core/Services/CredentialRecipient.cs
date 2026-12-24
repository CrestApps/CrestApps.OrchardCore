using CrestApps.OrchardCore.Learning.Credentials.Core.OpenBadges;

namespace CrestApps.OrchardCore.Learning.Credentials.Core.Services;

/// <summary>
/// The person a credential is awarded to and the identity the credential names them by, only ever as a salted hash.
/// </summary>
/// <remarks>
/// The credential names the recipient by <see cref="Identifier"/> when it is set, as <see cref="IdentityType"/>
/// (<see cref="CredentialIdentityHash.EmailAddress"/> when that is empty): a resolver sets them to name the person by
/// another identity, such as a guardian's e-mail address. Otherwise it names them by <see cref="Email"/>, and a person
/// without an e-mail address by their user id (<see cref="CredentialIdentityHash.SystemId"/>).
/// </remarks>
/// <param name="UserId">The user id.</param>
/// <param name="Email">The e-mail address, which the credential names only as a salted hash.</param>
public sealed record CredentialRecipient(string UserId, string Email)
{
    /// <summary>
    /// Gets the Open Badges 3.0 identity type of <see cref="Identifier"/>: one of the specification's identifier types,
    /// or a type that starts with <c>ext:</c>. Empty means <see cref="CredentialIdentityHash.EmailAddress"/>.
    /// </summary>
    public string IdentityType { get; init; }

    /// <summary>
    /// Gets the identifier the credential names the recipient by, in place of their own e-mail address or user id.
    /// </summary>
    public string Identifier { get; init; }

    /// <summary>
    /// Gets what <see cref="Identifier"/> is, as staff and the recipient read it on the award, such as "Guardian's
    /// e-mail address". It is kept with the award, never put in the credential, and must not hold the identifier.
    /// </summary>
    public string IdentityDescription { get; init; }

    /// <summary>
    /// Gets the identity the credential names the recipient by: <see cref="Identifier"/> when it is set, else the
    /// e-mail address, else the user id.
    /// </summary>
    /// <returns>
    /// The identity type, the identifier and, for an identifier the resolver set, its description; <see langword="null"/>
    /// values when there is none.
    /// </returns>
    public (string IdentityType, string Identifier, string Description) GetIdentity()
    {
        if (!string.IsNullOrWhiteSpace(Identifier))
        {
            return (
                string.IsNullOrWhiteSpace(IdentityType) ? CredentialIdentityHash.EmailAddress : IdentityType.Trim(),
                Identifier.Trim(),
                string.IsNullOrWhiteSpace(IdentityDescription) ? null : IdentityDescription.Trim());
        }

        if (!string.IsNullOrWhiteSpace(Email))
        {
            return (CredentialIdentityHash.EmailAddress, Email.Trim(), null);
        }

        if (!string.IsNullOrWhiteSpace(UserId))
        {
            return (CredentialIdentityHash.SystemId, UserId.Trim(), null);
        }

        return (null, null, null);
    }
}
