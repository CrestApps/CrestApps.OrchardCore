using Microsoft.Data.Sqlite;

namespace CrestApps.OrchardCore.SiteBackups.Core.Stores;

/// <summary>
/// Tells a full disk from other errors.
/// </summary>
internal static class DiskErrors
{
    private const int UnixNoSpace = 28;
    private const int UnixQuota = 122;
    private const int WindowsHandleDiskFull = unchecked((int)0x80070027);
    private const int WindowsDiskFull = unchecked((int)0x80070070);
    private const int SqliteFull = 13;

    /// <summary>
    /// Gets whether an error says that there is no room left.
    /// </summary>
    /// <param name="exception">The error.</param>
    /// <returns><see langword="true"/> when the disk is full.</returns>
    public static bool IsFull(Exception exception)
        => exception switch
        {
            SqliteException sqlite => sqlite.SqliteErrorCode == SqliteFull,
            IOException io => io.HResult is UnixNoSpace or UnixQuota or WindowsHandleDiskFull or WindowsDiskFull,
            _ => false,
        };
}
