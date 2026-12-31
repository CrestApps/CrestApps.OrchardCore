using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// A secret token the site made (see <see cref="SecretTokens"/>) as it can be shown again, such as the one in the address of a
/// private feed. The token is kept as its hash, which it is found by, and protected with the tenant's data protection keys.
/// A site that lost those keys, by a move or a restore without them, can't show the token any more, but the hash still finds it, so
/// the address given out goes on working. A page then says so, and offers to make a new token; it never takes the token for
/// missing, and never replaces it because someone looked.
/// </summary>
/// <param name="Status">Whether there is a token, and it can be shown.</param>
/// <param name="Value">The token, or <see langword="null"/> unless it is <see cref="StoredTokenStatus.Readable"/>.</param>
public readonly record struct StoredToken(StoredTokenStatus Status, string Value)
{
    /// <summary>
    /// Reads a stored token.
    /// </summary>
    /// <param name="dataProtectionProvider">The tenant's data protection provider.</param>
    /// <param name="purpose">The purpose the token was protected for.</param>
    /// <param name="hash">The stored hash of the token, or <see langword="null"/>.</param>
    /// <param name="protectedToken">The stored, protected token, or <see langword="null"/>.</param>
    /// <param name="plainToken">
    /// The token in clear text, as records from before tokens were hashed still keep it, or <see langword="null"/>. It is read
    /// when the protected one can't be.
    /// </param>
    /// <returns>The token.</returns>
    public static StoredToken Read(
        IDataProtectionProvider dataProtectionProvider,
        string purpose,
        string hash,
        string protectedToken,
        string plainToken)
    {
        ArgumentNullException.ThrowIfNull(dataProtectionProvider);
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        if (Unprotect(dataProtectionProvider, purpose, protectedToken) is { Length: > 0 } token)
        {
            return new StoredToken(StoredTokenStatus.Readable, token);
        }

        if (!string.IsNullOrEmpty(plainToken))
        {
            return new StoredToken(StoredTokenStatus.Readable, plainToken);
        }

        return string.IsNullOrEmpty(hash) && string.IsNullOrEmpty(protectedToken)
            ? default
            : new StoredToken(StoredTokenStatus.Unreadable, null);
    }

    private static string Unprotect(IDataProtectionProvider dataProtectionProvider, string purpose, string protectedToken)
    {
        try
        {
            return dataProtectionProvider.UnprotectSetting(purpose, protectedToken);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
