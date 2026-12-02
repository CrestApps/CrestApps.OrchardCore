namespace CrestApps.OrchardCore.SensitiveData;

/// <summary>
/// Keeps the network address a request came from the way a setting says (<see cref="RemoteAddressStorageMode"/>): not at
/// all, as a keyed hash (<see cref="IKeyedHasher"/>, the tenant's random key), as it is, or encrypted with the tenant's
/// data protection keys. Every module that records request addresses, such as consent evidence, keeps them through it.
/// </summary>
public interface IRemoteAddressProtector
{
    /// <summary>
    /// Keeps an address the given way.
    /// </summary>
    /// <param name="purpose">What the address is kept for; a hash or a cipher of one purpose is never read for another.</param>
    /// <param name="address">The address as the request gave it; an IPv4 address mapped to IPv6 is kept as IPv4.</param>
    /// <param name="mode">How to keep it.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The kept address, or <see langword="null"/> when there is none or the mode keeps none.</returns>
    Task<StoredRemoteAddress> StoreAsync(string purpose, string address, RemoteAddressStorageMode mode, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns whether a kept address is the given one, whatever way it was kept.
    /// </summary>
    /// <param name="purpose">What the address was kept for.</param>
    /// <param name="stored">The kept address.</param>
    /// <param name="address">The address to check.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when they are the same address.</returns>
    Task<bool> MatchesAsync(string purpose, StoredRemoteAddress stored, string address, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the address a record kept as it is or encrypted; a hash can't show it.
    /// </summary>
    /// <param name="purpose">What the address was kept for.</param>
    /// <param name="stored">The kept address.</param>
    /// <returns>The address, or <see langword="null"/> when it was hashed or can no longer be decrypted.</returns>
    string Reveal(string purpose, StoredRemoteAddress stored);

    /// <summary>
    /// Keeps an already kept address another way, as far as it can: an address kept as it is or encrypted can be kept any
    /// way; a hashed one stays hashed, since a hash can't give the address back, unless the new mode keeps none.
    /// </summary>
    /// <param name="purpose">What the address was kept for.</param>
    /// <param name="stored">The kept address.</param>
    /// <param name="mode">The new way.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The address kept the new way, or <see langword="null"/> when the new mode keeps none.</returns>
    Task<StoredRemoteAddress> ConvertAsync(string purpose, StoredRemoteAddress stored, RemoteAddressStorageMode mode, CancellationToken cancellationToken = default);
}
