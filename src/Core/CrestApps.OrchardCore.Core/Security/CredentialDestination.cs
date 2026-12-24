namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Tells whether a connection still points at the server its stored credentials were entered for. An editor never shows a
/// stored credential and keeps it when it is left blank, so without this check a person who may edit the connection, but
/// does not know the credential, could send it to a server of their own by changing the address.
/// </summary>
public static class CredentialDestination
{
    /// <summary>
    /// Whether two addresses are on the same server: the same scheme, host and port.
    /// </summary>
    /// <param name="currentAddress">The stored address, or a blank one when none is stored yet.</param>
    /// <param name="newAddress">The new address.</param>
    /// <returns>
    /// <see langword="true"/> when the server stays the same or no address is stored yet; <see langword="false"/> when it
    /// changes, or when one of the addresses is not absolute and they are not equal.
    /// </returns>
    public static bool IsSameServer(string currentAddress, string newAddress)
    {
        if (string.IsNullOrWhiteSpace(currentAddress))
        {
            return true;
        }

        if (!Uri.TryCreate(currentAddress.Trim(), UriKind.Absolute, out var current) ||
            !Uri.TryCreate(newAddress?.Trim(), UriKind.Absolute, out var next))
        {
            return string.Equals(currentAddress.Trim(), newAddress?.Trim(), StringComparison.Ordinal);
        }

        try
        {
            return string.Equals(current.Scheme, next.Scheme, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(current.IdnHost, next.IdnHost, StringComparison.OrdinalIgnoreCase) &&
                current.Port == next.Port;
        }
        catch (UriFormatException)
        {
            // An address can be created with a host that has no international form, and only says so when that is read.
            return string.Equals(currentAddress.Trim(), newAddress.Trim(), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Whether a stored credential would be sent to another server than before. Unlike <see cref="IsSameServer(string, string)"/>,
    /// a first address counts too: nobody knows which server a credential stored without an address was entered for.
    /// </summary>
    /// <param name="currentAddress">The stored address, or a blank one when none is stored.</param>
    /// <param name="newAddress">The new address.</param>
    /// <returns><see langword="true"/> when the server changes or gets its first address.</returns>
    public static bool IsAnotherServer(string currentAddress, string newAddress)
        => !IsSameServer(currentAddress, newAddress) ||
            (string.IsNullOrWhiteSpace(currentAddress) && !string.IsNullOrWhiteSpace(newAddress));

    /// <summary>
    /// Whether two hosts and ports are the same server.
    /// </summary>
    /// <param name="currentHost">The stored host, or a blank one when none is stored yet.</param>
    /// <param name="currentPort">The stored port, or <see langword="null"/> for the default port.</param>
    /// <param name="newHost">The new host.</param>
    /// <param name="newPort">The new port, or <see langword="null"/> for the default port.</param>
    /// <param name="defaultPort">The port used when none is given.</param>
    /// <returns><see langword="true"/> when the server stays the same or no host is stored yet.</returns>
    public static bool IsSameServer(string currentHost, int? currentPort, string newHost, int? newPort, int defaultPort)
        => string.IsNullOrWhiteSpace(currentHost) ||
            (string.Equals(currentHost.Trim(), newHost?.Trim(), StringComparison.OrdinalIgnoreCase) &&
            (currentPort ?? defaultPort) == (newPort ?? defaultPort));
}
