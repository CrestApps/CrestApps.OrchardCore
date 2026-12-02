namespace CrestApps.OrchardCore.SensitiveData;

/// <summary>
/// A network address as a record keeps it, with the way it was kept, so it is read back, matched or kept another way
/// later (see <see cref="IRemoteAddressProtector"/>).
/// </summary>
public sealed class StoredRemoteAddress
{
    /// <summary>
    /// Gets or sets how <see cref="Value"/> keeps the address: <see cref="RemoteAddressStorageMode.Hashed"/>,
    /// <see cref="RemoteAddressStorageMode.PlainText"/> or <see cref="RemoteAddressStorageMode.Encrypted"/>.
    /// </summary>
    public RemoteAddressStorageMode Mode { get; set; }

    /// <summary>
    /// Gets or sets the address, its keyed hash or its cipher, as <see cref="Mode"/> says.
    /// </summary>
    public string Value { get; set; }
}
