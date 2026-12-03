using Microsoft.AspNetCore.DataProtection;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Protects and reads a short-lived binary payload, such as an entry kept in the distributed cache, with the tenant's data
/// protection keys. A secret a settings object stores is protected with <see cref="ProtectedSettingExtensions"/> instead.
/// </summary>
public static class ProtectedPayloadExtensions
{
    /// <summary>
    /// Protects a payload for one purpose.
    /// </summary>
    /// <param name="dataProtectionProvider">The tenant's data protection provider.</param>
    /// <param name="purpose">The purpose the payload is protected for.</param>
    /// <param name="payload">The payload in clear.</param>
    /// <returns>The protected payload.</returns>
    public static byte[] ProtectPayload(this IDataProtectionProvider dataProtectionProvider, string purpose, byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(dataProtectionProvider);
        ArgumentException.ThrowIfNullOrEmpty(purpose);
        ArgumentNullException.ThrowIfNull(payload);

        return dataProtectionProvider.CreateProtector(purpose).Protect(payload);
    }

    /// <summary>
    /// Reads a payload protected for one purpose.
    /// </summary>
    /// <param name="dataProtectionProvider">The tenant's data protection provider.</param>
    /// <param name="purpose">The purpose the payload was protected for.</param>
    /// <param name="protectedPayload">The protected payload.</param>
    /// <returns>The payload in clear.</returns>
    /// <exception cref="System.Security.Cryptography.CryptographicException">The payload can't be read with the tenant's keys.</exception>
    public static byte[] UnprotectPayload(this IDataProtectionProvider dataProtectionProvider, string purpose, byte[] protectedPayload)
    {
        ArgumentNullException.ThrowIfNull(dataProtectionProvider);
        ArgumentException.ThrowIfNullOrEmpty(purpose);
        ArgumentNullException.ThrowIfNull(protectedPayload);

        return dataProtectionProvider.CreateProtector(purpose).Unprotect(protectedPayload);
    }
}
