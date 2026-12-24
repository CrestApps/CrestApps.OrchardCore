using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Protects and reads the secrets a settings object stores, such as an API key or a connection string, with the
/// tenant's data protection keys.
/// </summary>
/// <remarks>
/// A secret is stored protected for one purpose and read back with the same purpose. An empty value stays empty, so a
/// setting that holds no secret needs no special case. A protected value written with keys the tenant no longer has
/// (after a key ring was lost or the settings were copied from another environment) can't be read; read it with
/// <see cref="UnprotectSettingOrDefault"/> where the feature should treat it as not entered, and with
/// <see cref="UnprotectSetting"/> where the caller must stop.
/// </remarks>
public static class ProtectedSettingExtensions
{
    // Everything Data Protection protects starts with the same four bytes, 09 F0 C9 F0, which read like this as text.
    private const string ProtectedPrefix = "CfDJ8";

    // The shortest text it can be: the header, the key id, the nonce or key modifier, and the authentication tag.
    private const int MinProtectedLength = 80;

    /// <summary>
    /// Protects a secret for storage in settings.
    /// </summary>
    /// <param name="dataProtectionProvider">The tenant's data protection provider.</param>
    /// <param name="purpose">The purpose the secret is protected for.</param>
    /// <param name="value">The secret in clear text.</param>
    /// <returns>The protected secret, or <paramref name="value"/> itself when it is empty.</returns>
    public static string ProtectSetting(
        this IDataProtectionProvider dataProtectionProvider,
        string purpose,
        string value)
    {
        ArgumentNullException.ThrowIfNull(dataProtectionProvider);
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        if (string.IsNullOrEmpty(value))
        {
            return value;
        }

        return dataProtectionProvider.CreateProtector(purpose).Protect(value);
    }

    /// <summary>
    /// Protects a secret that may be protected already, such as one that a recipe or an API call merged into a stored
    /// record. A value that is protected is returned as it is, also when this tenant can't read it.
    /// </summary>
    /// <param name="dataProtectionProvider">The tenant's data protection provider.</param>
    /// <param name="purpose">The purpose the secret is protected for.</param>
    /// <param name="value">The secret in clear text, or already protected.</param>
    /// <returns>The protected secret, or <paramref name="value"/> itself when it is empty or already protected.</returns>
    public static string ProtectSettingOnce(
        this IDataProtectionProvider dataProtectionProvider,
        string purpose,
        string value)
    {
        ArgumentNullException.ThrowIfNull(dataProtectionProvider);
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        return IsProtectedSetting(value)
            ? value
            : dataProtectionProvider.ProtectSetting(purpose, value);
    }

    /// <summary>
    /// Returns whether a value was written by Data Protection, for any purpose and by any tenant. White space, padding and
    /// the characters of standard Base64 don't hide it, because it may still be readable with them.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the value is protected; <see langword="false"/> when it is clear text or empty.</returns>
    public static bool IsProtectedSetting(string value)
    {
        if (value is not { Length: >= MinProtectedLength })
        {
            return false;
        }

        var text = string.Concat(value.Where(character => !char.IsWhiteSpace(character)))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        return text.Length >= MinProtectedLength &&
            text.StartsWith(ProtectedPrefix, StringComparison.Ordinal) &&
            Base64Url.IsValid(text);
    }

    /// <summary>
    /// Returns whether a value is a secret this tenant protected for a purpose. Other text that Data Protection wrote, such
    /// as a bearer token another ASP.NET Core application issued, is not.
    /// </summary>
    /// <param name="dataProtectionProvider">The tenant's data protection provider.</param>
    /// <param name="purpose">The purpose the secret would be protected for.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when this tenant can read the value; otherwise, <see langword="false"/>.</returns>
    public static bool CanUnprotectSetting(
        this IDataProtectionProvider dataProtectionProvider,
        string purpose,
        string value)
    {
        ArgumentNullException.ThrowIfNull(dataProtectionProvider);
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        if (!IsProtectedSetting(value))
        {
            return false;
        }

        try
        {
            dataProtectionProvider.UnprotectSetting(purpose, value);

            return true;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }

    /// <summary>
    /// Reads a protected secret from settings.
    /// </summary>
    /// <param name="dataProtectionProvider">The tenant's data protection provider.</param>
    /// <param name="purpose">The purpose the secret was protected for.</param>
    /// <param name="protectedValue">The stored, protected secret.</param>
    /// <returns>The secret in clear text, or <see langword="null"/> when none is stored.</returns>
    /// <exception cref="CryptographicException">The stored value can't be read with the tenant's keys.</exception>
    public static string UnprotectSetting(
        this IDataProtectionProvider dataProtectionProvider,
        string purpose,
        string protectedValue)
    {
        ArgumentNullException.ThrowIfNull(dataProtectionProvider);
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        if (string.IsNullOrEmpty(protectedValue))
        {
            return null;
        }

        return dataProtectionProvider.CreateProtector(purpose).Unprotect(protectedValue);
    }

    /// <summary>
    /// Applies what a settings form posted for a secret: a new value is protected and replaces the stored one, a blank
    /// value keeps the stored one (the form never shows a stored secret, so leaving the field empty means "no change"),
    /// and <paramref name="remove"/> clears it. To keep secrets out of deployment plans, export settings with
    /// <c>ProtectedSettingsDeploymentSerializer</c>, which leaves protected members out.
    /// </summary>
    /// <param name="dataProtectionProvider">The tenant's data protection provider.</param>
    /// <param name="purpose">The purpose the secret is protected for.</param>
    /// <param name="existing">The stored, protected secret.</param>
    /// <param name="posted">The value the form posted, in clear text; blank when the user did not enter one.</param>
    /// <param name="remove">Whether the user asked to remove the stored secret.</param>
    /// <returns>The protected value to store.</returns>
    public static string ApplySecret(
        this IDataProtectionProvider dataProtectionProvider,
        string purpose,
        string existing,
        string posted,
        bool remove = false)
    {
        ArgumentNullException.ThrowIfNull(dataProtectionProvider);
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        if (remove)
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(posted)
            ? existing
            : dataProtectionProvider.ProtectSetting(purpose, posted.Trim());
    }

    /// <summary>
    /// Returns whether a secret is stored, for a settings form that shows "a key is saved" instead of the key.
    /// </summary>
    /// <param name="storedValue">The stored, protected secret.</param>
    public static bool HasSecret(string storedValue)
        => !string.IsNullOrEmpty(storedValue);

    /// <summary>
    /// Reads a protected secret from settings, and logs a warning and treats the secret as not entered when it can't
    /// be read.
    /// </summary>
    /// <param name="dataProtectionProvider">The tenant's data protection provider.</param>
    /// <param name="purpose">The purpose the secret was protected for.</param>
    /// <param name="protectedValue">The stored, protected secret.</param>
    /// <param name="logger">The logger the warning is written to.</param>
    /// <param name="settingName">The name of the secret in the warning, such as <c>EasyPost API key</c>.</param>
    /// <returns>The secret in clear text, or <see langword="null"/> when none is stored or it can't be read.</returns>
    public static string UnprotectSettingOrDefault(
        this IDataProtectionProvider dataProtectionProvider,
        string purpose,
        string protectedValue,
        ILogger logger,
        string settingName)
    {
        ArgumentNullException.ThrowIfNull(logger);

        try
        {
            return dataProtectionProvider.UnprotectSetting(purpose, protectedValue);
        }
        catch (CryptographicException exception)
        {
            logger.LogWarning(exception, "The stored {SettingName} couldn't be read with this site's data protection keys; enter it again in its settings.", settingName);

            return null;
        }
    }
}
