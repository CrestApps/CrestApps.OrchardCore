namespace CrestApps.OrchardCore.Core.Security;

/// <summary>
/// Tells whether an FTP or SFTP connection still sends its stored credentials the way they were entered for, beyond the
/// host and port <see cref="CredentialDestination"/> compares: to a server that proves it is the same one, through the same
/// proxy, and protected at least as well as before. The editors and the recipes and APIs that change a connection use the
/// same rules.
/// </summary>
public static class FileTransferDestination
{
    private const string Sha256Prefix = "SHA256:";

    private static readonly char[] _fingerprintSeparators = [',', ';', ' ', '\t', '\r', '\n'];

    /// <summary>
    /// Whether a server that is accepted now was accepted before. Whoever accepts another key could answer in the server's
    /// place and receive its password.
    /// </summary>
    /// <param name="currentFingerprint">The stored host key fingerprints, or a blank text when none is stored.</param>
    /// <param name="newFingerprint">The new host key fingerprints.</param>
    /// <returns>
    /// <see langword="true"/> when no fingerprint is added, so also when one of several is removed, or when none is left,
    /// because a connection without one is never opened; <see langword="false"/> when one is added or changed. A first
    /// fingerprint counts as added: nothing tells which server the stored credentials were entered for.
    /// </returns>
    public static bool IsSameHostKey(string currentFingerprint, string newFingerprint)
        => !SplitFingerprints(newFingerprint).Except(SplitFingerprints(currentFingerprint), StringComparer.Ordinal).Any();

    /// <summary>
    /// Whether a connection goes through no other proxy than before. Every byte of the connection passes through its proxy.
    /// </summary>
    /// <param name="currentType">The stored type of proxy. A blank one, or <c>None</c>, means that no proxy is used.</param>
    /// <param name="currentHost">The stored host of the proxy.</param>
    /// <param name="currentPort">The stored port of the proxy.</param>
    /// <param name="newType">The new type of proxy.</param>
    /// <param name="newHost">The new host of the proxy.</param>
    /// <param name="newPort">The new port of the proxy.</param>
    /// <returns>
    /// <see langword="true"/> when the proxy stays the same or is removed, because the connection then goes straight to the
    /// server its credentials were entered for; <see langword="false"/> when a proxy is added or changed.
    /// </returns>
    public static bool IsSameProxy(string currentType, string currentHost, int? currentPort, string newType, string newHost, int? newPort)
        => !UsesProxy(newType) ||
            (UsesProxy(currentType) &&
            string.Equals(currentType.Trim(), newType.Trim(), StringComparison.OrdinalIgnoreCase) &&
            string.Equals(currentHost?.Trim() ?? string.Empty, newHost?.Trim() ?? string.Empty, StringComparison.OrdinalIgnoreCase) &&
            currentPort == newPort);

    /// <summary>
    /// Whether an FTP connection protects its password less than before: its encryption is weaker, or any certificate is
    /// accepted where the server's was checked.
    /// </summary>
    /// <param name="currentMode">The stored encryption mode. A blank one means no encryption.</param>
    /// <param name="currentAcceptsAnyCertificate">Whether the stored connection accepts any certificate.</param>
    /// <param name="newMode">The new encryption mode.</param>
    /// <param name="newAcceptsAnyCertificate">Whether the new connection accepts any certificate.</param>
    /// <returns>
    /// <see langword="true"/> when the password is less protected. A connection that was not encrypted has nothing to lose,
    /// so encrypting it never counts, whichever certificates it accepts.
    /// </returns>
    public static bool IsLessProtected(string currentMode, bool currentAcceptsAnyCertificate, string newMode, bool newAcceptsAnyCertificate)
    {
        var current = GetProtection(currentMode);

        return GetProtection(newMode) < current ||
            (current > 0 && newAcceptsAnyCertificate && !currentAcceptsAnyCertificate);
    }

    // The prefix and the padding of a SHA-256 fingerprint are optional, so the same key written without them stays the same.
    private static IEnumerable<string> SplitFingerprints(string fingerprint)
        => (fingerprint ?? string.Empty)
            .Split(_fingerprintSeparators, StringSplitOptions.RemoveEmptyEntries)
            .Select(value => (value.StartsWith(Sha256Prefix, StringComparison.OrdinalIgnoreCase) ? value[Sha256Prefix.Length..] : value).TrimEnd('='));

    private static bool UsesProxy(string type)
        => !string.IsNullOrWhiteSpace(type) && !string.Equals(type.Trim(), "None", StringComparison.OrdinalIgnoreCase);

    // The modes of the FTP client, by name or number. Auto falls back to no encryption when the server offers none.
    private static int GetProtection(string mode)
        => mode?.Trim().ToUpperInvariant() switch
        {
            "IMPLICIT" or "1" or "EXPLICIT" or "2" => 2,
            "AUTO" or "3" => 1,
            _ => 0,
        };
}
