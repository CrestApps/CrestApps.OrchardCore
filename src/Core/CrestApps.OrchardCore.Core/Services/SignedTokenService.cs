using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Core.Services;

/// <summary>
/// Creates and reads signed, time-limited tokens, such as the token in a link that opens one order or pays one
/// transaction.
/// </summary>
/// <remarks>
/// A token is the value protected with the tenant's data protection keys, for one purpose, with an expiry. It cannot be
/// forged, altered to name another value, used for another purpose, or used after it expires.
/// <para>
/// Tokens use the format of ASP.NET Core's time-limited data protector, so tokens created before stay valid, but the
/// expiry is checked against the injected <see cref="IClock"/> rather than the machine's clock.
/// </para>
/// </remarks>
public sealed class SignedTokenService
{
    // The purpose ASP.NET Core's time-limited data protector adds, and the size of the expiry it puts before the value.
    private const string TimeLimitedPurpose = "Microsoft.AspNetCore.DataProtection.TimeLimitedDataProtector.v1";
    private const int ExpiryLength = sizeof(ulong);

    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SignedTokenService"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The tenant's data protection provider.</param>
    /// <param name="clock">The clock that sets the expiry and checks it again after the protector's own check.</param>
    public SignedTokenService(
        IDataProtectionProvider dataProtectionProvider,
        IClock clock)
    {
        _dataProtectionProvider = dataProtectionProvider;
        _clock = clock;
    }

    /// <summary>
    /// Returns a token that holds the value for the given purpose until the lifetime ends.
    /// </summary>
    /// <param name="purpose">The purpose the token is for. Only the same purpose reads it.</param>
    /// <param name="value">The value the token holds.</param>
    /// <param name="lifetime">How long the token keeps working.</param>
    public string Protect(string purpose, string value, TimeSpan lifetime)
    {
        ArgumentException.ThrowIfNullOrEmpty(purpose);
        ArgumentNullException.ThrowIfNull(value);

        var expires = new DateTimeOffset(DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc)) + lifetime;
        var valueBytes = Encoding.UTF8.GetBytes(value);
        var payload = new byte[ExpiryLength + valueBytes.Length];

        BinaryPrimitives.WriteUInt64BigEndian(payload, (ulong)expires.UtcTicks);
        valueBytes.CopyTo(payload, ExpiryLength);

        return WebEncoders.Base64UrlEncode(CreateProtector(purpose).Protect(payload));
    }

    /// <summary>
    /// Returns the value a token holds, or <see langword="null"/> when the token is empty, altered, expired, created for
    /// another purpose or protected with another site's keys.
    /// </summary>
    /// <param name="purpose">The purpose the token was created for.</param>
    /// <param name="token">The token to read.</param>
    public string Unprotect(string purpose, string token)
    {
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        try
        {
            var payload = CreateProtector(purpose).Unprotect(WebEncoders.Base64UrlDecode(token));

            if (payload.Length <= ExpiryLength)
            {
                return null;
            }

            var expiresTicks = BinaryPrimitives.ReadUInt64BigEndian(payload);

            if (expiresTicks > (ulong)DateTime.MaxValue.Ticks ||
                new DateTime((long)expiresTicks, DateTimeKind.Utc) <= DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc))
            {
                return null;
            }

            return Encoding.UTF8.GetString(payload, ExpiryLength, payload.Length - ExpiryLength);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return null;
        }
    }

    private IDataProtector CreateProtector(string purpose)
        => _dataProtectionProvider.CreateProtector(purpose).CreateProtector(TimeLimitedPurpose);
}
