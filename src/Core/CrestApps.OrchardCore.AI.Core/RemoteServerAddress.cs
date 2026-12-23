namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// Compares the addresses of remote servers. A stored credential was entered for one server, so it may only be kept while
/// the address stays on that server.
/// </summary>
public static class RemoteServerAddress
{
    /// <summary>
    /// Determines whether two addresses are the same server: the same scheme, host and port.
    /// </summary>
    /// <param name="current">The current address. When it is blank there is no server to leave yet, so any address counts as the same.</param>
    /// <param name="next">The other address.</param>
    /// <returns><see langword="true"/> when both are the same server.</returns>
    public static bool IsSameServer(string current, string next)
    {
        if (string.IsNullOrWhiteSpace(current) || string.Equals(current.Trim(), next?.Trim(), StringComparison.Ordinal))
        {
            return true;
        }

        if (!Uri.TryCreate(current.Trim(), UriKind.Absolute, out var currentAddress) ||
            !Uri.TryCreate(next?.Trim(), UriKind.Absolute, out var nextAddress))
        {
            return false;
        }

        try
        {
            return string.Equals(currentAddress.Scheme, nextAddress.Scheme, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(currentAddress.IdnHost, nextAddress.IdnHost, StringComparison.OrdinalIgnoreCase) &&
                currentAddress.Port == nextAddress.Port;
        }
        catch (UriFormatException)
        {
            // An address can be created with a host that has no international form, and only says so when that is read.
            return false;
        }
    }
}
