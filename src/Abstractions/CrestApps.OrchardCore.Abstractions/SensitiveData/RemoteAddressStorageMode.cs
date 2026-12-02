namespace CrestApps.OrchardCore.SensitiveData;

/// <summary>
/// How a record keeps the network address a request came from.
/// </summary>
public enum RemoteAddressStorageMode
{
    /// <summary>
    /// No address is kept.
    /// </summary>
    Disabled,

    /// <summary>
    /// Only a keyed hash of the address is kept: it can confirm that a given address is the one recorded, but can't
    /// show the address.
    /// </summary>
    Hashed,

    /// <summary>
    /// The address is kept as it is.
    /// </summary>
    PlainText,

    /// <summary>
    /// The address is kept encrypted at rest with the tenant's data protection keys.
    /// </summary>
    Encrypted,
}
