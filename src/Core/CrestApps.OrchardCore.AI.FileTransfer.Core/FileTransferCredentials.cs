using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.OrchardCore.AI.Core;

namespace CrestApps.OrchardCore.AI.FileTransfer.Core;

/// <summary>
/// Which server each credential of an FTP or SFTP connection was entered for. The editors, the recipes and the APIs of the
/// AI file sources and the MCP resources all decide with it whether a stored credential may be kept.
/// </summary>
public static class FileTransferCredentials
{
    /// <summary>
    /// Describes the credentials of an FTP or FTPS connection.
    /// </summary>
    /// <param name="source">The resource type or connector whose records use the connection.</param>
    public static RemoteConnectionCredentials ForFtp(string source)
        => new(source, typeof(FtpConnectionMetadata), nameof(FtpConnectionMetadata.Host), FtpResourceConstants.DataProtectionPurpose, IsSameFtpServer);

    /// <summary>
    /// Describes the credentials of an SFTP connection.
    /// </summary>
    /// <param name="source">The resource type or connector whose records use the connection.</param>
    public static RemoteConnectionCredentials ForSftp(string source)
        => new(source, typeof(SftpConnectionMetadata), nameof(SftpConnectionMetadata.Host), SftpResourceConstants.DataProtectionPurpose, IsSameSftpServer);

    /// <summary>
    /// Determines whether two FTP connections send the password to the same server.
    /// </summary>
    /// <param name="stored">The stored connection.</param>
    /// <param name="next">The connection that replaces it.</param>
    public static bool IsSameServer(FtpConnectionMetadata stored, FtpConnectionMetadata next)
        => IsSameFtpServer(Serialize(stored), Serialize(next), nameof(FtpConnectionMetadata.Password));

    /// <summary>
    /// Determines whether two SFTP connections send a credential to the same server.
    /// </summary>
    /// <param name="stored">The stored connection.</param>
    /// <param name="next">The connection that replaces it.</param>
    /// <param name="credential">The name of the credential, such as <c>Password</c>.</param>
    public static bool IsSameServer(SftpConnectionMetadata stored, SftpConnectionMetadata next, string credential)
        => IsSameSftpServer(Serialize(stored), Serialize(next), credential);

    /// <summary>
    /// Determines whether an SFTP connection goes through a proxy.
    /// </summary>
    /// <param name="connection">The connection.</param>
    public static bool UsesProxy(SftpConnectionMetadata connection)
        => GetProxyType(Serialize(connection)) is not null;

    private static bool IsSameFtpServer(JsonObject stored, JsonObject next, string credential)
        => RemoteConnectionCredentials.IsSameAddress(stored, next, nameof(FtpConnectionMetadata.Host), nameof(FtpConnectionMetadata.Port), defaultPort: 21);

    private static bool IsSameSftpServer(JsonObject stored, JsonObject next, string credential)
    {
        var sameProxy = IsSameProxy(stored, next);

        if (string.Equals(credential, nameof(SftpConnectionMetadata.ProxyPassword), StringComparison.OrdinalIgnoreCase))
        {
            return sameProxy;
        }

        // Through another proxy, another server can answer at the same address. The host key would tell them apart, but an
        // earlier change may have replaced it.
        return sameProxy &&
            RemoteConnectionCredentials.IsSameAddress(stored, next, nameof(SftpConnectionMetadata.Host), nameof(SftpConnectionMetadata.Port), defaultPort: 22);
    }

    private static bool IsSameProxy(JsonObject stored, JsonObject next)
    {
        var storedType = GetProxyType(stored);

        return string.Equals(storedType, GetProxyType(next), StringComparison.OrdinalIgnoreCase) &&
            (storedType is null || RemoteConnectionCredentials.IsSameAddress(stored, next, nameof(SftpConnectionMetadata.ProxyHost), nameof(SftpConnectionMetadata.ProxyPort), defaultPort: null));
    }

    // No proxy is written as "None" or left out.
    private static string GetProxyType(JsonObject connection)
        => RemoteConnectionCredentials.GetText(connection, nameof(SftpConnectionMetadata.ProxyType)) is { } type && !string.Equals(type, "None", StringComparison.OrdinalIgnoreCase)
            ? type
            : null;

    private static JsonObject Serialize<TConnection>(TConnection connection)
        => JsonSerializer.SerializeToNode(connection) as JsonObject ?? [];
}
