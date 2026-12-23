using CrestApps.Core.Security;

namespace CrestApps.OrchardCore.Signatures.Core.Services;

/// <summary>
/// Keeps the network address and the user agent of a request as evidence, through CrestApps.Core's shared
/// <see cref="IRemoteAddressProtector"/>: hashed, encrypted, as it is, or not at all, for a purpose. The evidence of a
/// signature (<see cref="DefaultAssentEvidenceFactory"/>) and the proof of consent of Mailing Lists both keep addresses
/// through it, so there is one implementation.
/// </summary>
public sealed class EvidenceAddresses
{
    private readonly IRemoteAddressProtector _protector;

    /// <summary>
    /// Initializes a new instance of the <see cref="EvidenceAddresses"/> class.
    /// </summary>
    /// <param name="protector">CrestApps.Core's shared remote address protector.</param>
    public EvidenceAddresses(IRemoteAddressProtector protector)
    {
        _protector = protector;
    }

    /// <summary>
    /// Keeps an address the given way.
    /// </summary>
    /// <param name="purpose">The purpose the address is hashed and encrypted for.</param>
    /// <param name="address">The address as the request gave it.</param>
    /// <param name="mode">How to keep it.</param>
    /// <returns>The kept address, or <see langword="null"/> when there is none or none is kept.</returns>
    public StoredRemoteAddress Store(string purpose, string address, RemoteAddressStorageMode mode)
    {
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        return string.IsNullOrWhiteSpace(address)
            ? null
            : _protector.Store(purpose, address.Trim(), mode);
    }

    /// <summary>
    /// Keeps an address another way, as far as it can (see <see cref="IRemoteAddressProtector.Convert"/>). An encrypted
    /// address that can no longer be decrypted is kept as it is, unless the new mode keeps none.
    /// </summary>
    /// <param name="purpose">The purpose the address is hashed and encrypted for.</param>
    /// <param name="stored">The kept address.</param>
    /// <param name="mode">The new way.</param>
    /// <returns>The address kept the new way, or <see langword="null"/>.</returns>
    public StoredRemoteAddress Convert(string purpose, StoredRemoteAddress stored, RemoteAddressStorageMode mode)
    {
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        var converted = _protector.Convert(purpose, stored, mode);

        // An encrypted address that can no longer be decrypted (the Data Protection keys that encrypted it are gone) is
        // kept as it is, so it can still be read if the keys come back: only Disabled clears it.
        return converted is null && stored is { Mode: RemoteAddressStorageMode.Encrypted } && mode != RemoteAddressStorageMode.Disabled
            ? stored
            : converted;
    }

    /// <summary>
    /// Returns a kept address as it is, when it was kept as it is or encrypted.
    /// </summary>
    /// <param name="purpose">The purpose the address was kept for.</param>
    /// <param name="stored">The kept address.</param>
    /// <returns>The address, or <see langword="null"/> when it was hashed or not kept.</returns>
    public string Reveal(string purpose, StoredRemoteAddress stored)
    {
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        return stored is null ? null : _protector.Reveal(purpose, stored);
    }

    /// <summary>
    /// Returns whether a kept address is the given one.
    /// </summary>
    /// <param name="purpose">The purpose the address was kept for.</param>
    /// <param name="stored">The kept address.</param>
    /// <param name="address">The address to check.</param>
    /// <returns><see langword="true"/> when they match.</returns>
    public bool Matches(string purpose, StoredRemoteAddress stored, string address)
    {
        ArgumentException.ThrowIfNullOrEmpty(purpose);

        return stored is not null && _protector.Matches(purpose, stored, address);
    }

    /// <summary>
    /// Trims a user agent and cuts it to <see cref="SignaturesConstants.MaxUserAgentLength"/>.
    /// </summary>
    /// <param name="userAgent">The user agent.</param>
    /// <returns>The user agent, or <see langword="null"/>.</returns>
    public static string CleanUserAgent(string userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return null;
        }

        var trimmed = userAgent.Trim();

        return trimmed.Length > SignaturesConstants.MaxUserAgentLength ? trimmed[..SignaturesConstants.MaxUserAgentLength] : trimmed;
    }
}
