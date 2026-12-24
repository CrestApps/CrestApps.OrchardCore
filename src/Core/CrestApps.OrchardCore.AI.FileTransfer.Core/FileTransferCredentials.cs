using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Recipes;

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
    /// Determines whether a changed FTP connection sends the stored password to the server it was entered for, and at least
    /// as protected as before.
    /// </summary>
    /// <param name="stored">The stored connection.</param>
    /// <param name="next">The connection that replaces it.</param>
    public static bool IsSameServer(FtpConnectionMetadata stored, FtpConnectionMetadata next)
        => IsSameFtpServer(Serialize(stored), Serialize(next), nameof(FtpConnectionMetadata.Password));

    /// <summary>
    /// Determines whether a changed SFTP connection sends a stored credential to the server it was entered for: the same
    /// address, with no other host key and through no other proxy.
    /// </summary>
    /// <param name="stored">The stored connection.</param>
    /// <param name="next">The connection that replaces it.</param>
    /// <param name="credential">The name of the credential, such as <c>Password</c>.</param>
    public static bool IsSameServer(SftpConnectionMetadata stored, SftpConnectionMetadata next, string credential)
        => IsSameSftpServer(Serialize(stored), Serialize(next), credential);

    private static bool IsSameFtpServer(JsonObject stored, JsonObject next, string credential)
        => !IngestionSourceCredentials.HasMoved(nameof(FtpConnectionMetadata), stored, next);

    // A proxy password goes to the proxy, everything else to the server.
    private static bool IsSameSftpServer(JsonObject stored, JsonObject next, string credential)
        => !IngestionSourceCredentials.HasMoved(
            nameof(SftpConnectionMetadata),
            stored,
            next,
            proxy: string.Equals(credential, nameof(SftpConnectionMetadata.ProxyPassword), StringComparison.OrdinalIgnoreCase));

    private static JsonObject Serialize<TConnection>(TConnection connection)
        => JsonSerializer.SerializeToNode(connection) as JsonObject ?? [];
}
