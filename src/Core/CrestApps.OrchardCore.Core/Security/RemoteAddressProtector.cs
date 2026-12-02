using System.Net;
using CrestApps.OrchardCore.SensitiveData;

namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// The <see cref="IRemoteAddressProtector"/>: a hash through <see cref="IKeyedHasher"/>, a cipher through
/// <see cref="ISensitiveValueProtector"/>, both for the purpose the caller names.
/// </summary>
public sealed class RemoteAddressProtector : IRemoteAddressProtector
{
    private const string PurposePrefix = "CrestApps.OrchardCore.RemoteAddress.";

    private readonly IKeyedHasher _hasher;
    private readonly ISensitiveValueProtector _protector;

    /// <summary>
    /// Initializes a new instance of the <see cref="RemoteAddressProtector"/> class.
    /// </summary>
    /// <param name="hasher">The keyed hasher of the hashed addresses.</param>
    /// <param name="protector">The protector of the encrypted addresses.</param>
    public RemoteAddressProtector(IKeyedHasher hasher, ISensitiveValueProtector protector)
    {
        _hasher = hasher;
        _protector = protector;
    }

    /// <inheritdoc />
    public async Task<StoredRemoteAddress> StoreAsync(string purpose, string address, RemoteAddressStorageMode mode, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        var normalized = Normalize(address);

        if (normalized is null)
        {
            return null;
        }

        return mode switch
        {
            RemoteAddressStorageMode.PlainText => new StoredRemoteAddress { Mode = mode, Value = normalized },
            RemoteAddressStorageMode.Hashed => new StoredRemoteAddress { Mode = mode, Value = await _hasher.HashAsync(PurposePrefix + purpose, normalized, cancellationToken) },

            // No characters of the address are left in clear beside the cipher.
            RemoteAddressStorageMode.Encrypted => new StoredRemoteAddress { Mode = mode, Value = _protector.Protect(PurposePrefix + purpose, normalized, visibleCharacters: 0).Cipher },
            _ => null,
        };
    }

    /// <inheritdoc />
    public async Task<bool> MatchesAsync(string purpose, StoredRemoteAddress stored, string address, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        var normalized = Normalize(address);

        if (normalized is null || string.IsNullOrEmpty(stored?.Value))
        {
            return false;
        }

        if (stored.Mode == RemoteAddressStorageMode.Hashed)
        {
            return string.Equals(stored.Value, await _hasher.HashAsync(PurposePrefix + purpose, normalized, cancellationToken), StringComparison.OrdinalIgnoreCase);
        }

        return string.Equals(Reveal(purpose, stored), normalized, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public string Reveal(string purpose, StoredRemoteAddress stored)
    {
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        if (string.IsNullOrEmpty(stored?.Value))
        {
            return null;
        }

        return stored.Mode switch
        {
            RemoteAddressStorageMode.PlainText => stored.Value,
            RemoteAddressStorageMode.Encrypted => _protector.TryUnprotect(PurposePrefix + purpose, new ProtectedValue { Cipher = stored.Value }, out var clearText) ? clearText : null,
            _ => null,
        };
    }

    /// <inheritdoc />
    public async Task<StoredRemoteAddress> ConvertAsync(string purpose, StoredRemoteAddress stored, RemoteAddressStorageMode mode, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        if (stored is null || mode == RemoteAddressStorageMode.Disabled)
        {
            return null;
        }

        if (stored.Mode == mode)
        {
            return stored;
        }

        // A hash can't give the address back, so it stays a hash; so does an address that can no longer be decrypted.
        if (Reveal(purpose, stored) is not { } address)
        {
            return stored.Mode == RemoteAddressStorageMode.Hashed ? stored : null;
        }

        return await StoreAsync(purpose, address, mode, cancellationToken);
    }

    /// <summary>
    /// Returns an address the way it is kept: an IPv4 address mapped to IPv6 as IPv4, any other IP address in its
    /// standard form, anything else trimmed.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <returns>The address, or <see langword="null"/> when it is empty.</returns>
    public static string Normalize(string address)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return null;
        }

        var trimmed = address.Trim();

        if (!IPAddress.TryParse(trimmed, out var ip))
        {
            return trimmed;
        }

        return (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString();
    }
}
