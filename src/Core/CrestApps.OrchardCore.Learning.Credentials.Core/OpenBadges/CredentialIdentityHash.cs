using System.Security.Cryptography;
using System.Text;

namespace CrestApps.OrchardCore.Learning.Credentials.Core.OpenBadges;

/// <summary>
/// The Open Badges 3.0 identity hash: an algorithm name, a <c>$</c> and the hexadecimal hash of the identifier with the
/// salt appended, both in UTF-8. An e-mail address is trimmed and lowercased first, so the holder can prove it; any
/// other identifier is only trimmed.
/// </summary>
public static class CredentialIdentityHash
{
    /// <summary>
    /// The identity type of an e-mail address.
    /// </summary>
    public const string EmailAddress = "emailAddress";

    /// <summary>
    /// The identity type of the recipient's id in the issuer's system: the site's user id, used when the recipient has
    /// no e-mail address.
    /// </summary>
    public const string SystemId = "systemId";

    /// <summary>
    /// The prefix of an identity type that is not one of the Open Badges 3.0 identifier types.
    /// </summary>
    public const string ExtensionPrefix = "ext:";

    private const string _prefix = "sha256$";

    // The Open Badges 3.0 IdentifierTypeEnum. Any other type must start with "ext:".
    private static readonly HashSet<string> _identityTypes = new(StringComparer.Ordinal)
    {
        "name",
        "sourcedId",
        SystemId,
        "productId",
        "userName",
        "accountId",
        EmailAddress,
        "nationalIdentityNumber",
        "isbn",
        "issn",
        "lisSourcedId",
        "oneRosterSourcedId",
        "sisSourcedId",
        "ltiContextId",
        "ltiDeploymentId",
        "ltiToolId",
        "ltiPlatformId",
        "ltiUserId",
        "identifier",
    };

    /// <summary>
    /// Hashes an e-mail address with a salt.
    /// </summary>
    /// <param name="email">The e-mail address.</param>
    /// <param name="salt">The salt.</param>
    /// <returns><c>sha256$</c> and the lowercase hexadecimal SHA-256.</returns>
    public static string Hash(string email, string salt)
        => Hash(EmailAddress, email, salt);

    /// <summary>
    /// Hashes an identifier of a given identity type with a salt.
    /// </summary>
    /// <param name="identityType">The identity type, such as <see cref="EmailAddress"/> or <see cref="SystemId"/>.</param>
    /// <param name="identifier">The identifier.</param>
    /// <param name="salt">The salt.</param>
    /// <returns><c>sha256$</c> and the lowercase hexadecimal SHA-256.</returns>
    public static string Hash(string identityType, string identifier, string salt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(identifier);

        var normalized = identifier.Trim();

        if (IsEmailAddress(identityType))
        {
            normalized = normalized.ToLowerInvariant();
        }

        return _prefix + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalized + (salt ?? string.Empty))));
    }

    /// <summary>
    /// Makes a new random salt (128 bits, hexadecimal).
    /// </summary>
    /// <returns>The salt.</returns>
    public static string NewSalt()
        => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));

    /// <summary>
    /// Tells whether an e-mail address matches a hash.
    /// </summary>
    /// <param name="email">The e-mail address.</param>
    /// <param name="salt">The salt.</param>
    /// <param name="identityHash">The hash.</param>
    /// <returns><see langword="true"/> when it matches.</returns>
    public static bool Matches(string email, string salt, string identityHash)
        => Matches(EmailAddress, email, salt, identityHash);

    /// <summary>
    /// Tells whether an identifier of a given identity type matches a hash.
    /// </summary>
    /// <param name="identityType">The identity type.</param>
    /// <param name="identifier">The identifier.</param>
    /// <param name="salt">The salt.</param>
    /// <param name="identityHash">The hash.</param>
    /// <returns><see langword="true"/> when it matches.</returns>
    public static bool Matches(string identityType, string identifier, string salt, string identityHash)
    {
        if (string.IsNullOrWhiteSpace(identifier) || string.IsNullOrEmpty(identityHash))
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(Hash(identityType, identifier, salt)),
            Encoding.ASCII.GetBytes(identityHash.ToLowerInvariant()));
    }

    /// <summary>
    /// Tells whether an identity type may name a recipient in an Open Badges 3.0 credential: one of the specification's
    /// identifier types, or a type that starts with <c>ext:</c>.
    /// </summary>
    /// <param name="identityType">The identity type.</param>
    /// <returns><see langword="true"/> when it may.</returns>
    public static bool IsValidIdentityType(string identityType)
        => !string.IsNullOrEmpty(identityType) &&
            (_identityTypes.Contains(identityType) ||
                (identityType.StartsWith(ExtensionPrefix, StringComparison.Ordinal) && identityType.Length > ExtensionPrefix.Length && !identityType.Any(char.IsWhiteSpace)));

    private static bool IsEmailAddress(string identityType)
        => string.IsNullOrEmpty(identityType) || string.Equals(identityType, EmailAddress, StringComparison.Ordinal);
}
