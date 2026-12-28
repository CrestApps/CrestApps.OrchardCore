using System.Text.Json;
using OrchardCore.DisplayManagement.Handlers;

namespace CrestApps.OrchardCore.AI.FileTransfer.Core.Drivers;

/// <summary>
/// Small helpers the FTP and SFTP connection editors share.
/// </summary>
internal static class FileTransferFields
{
    /// <summary>
    /// Trims a posted value and stores a blank one as <see langword="null"/>.
    /// </summary>
    /// <param name="value">The posted value.</param>
    /// <returns>The value to store.</returns>
    public static string Trimmed(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// Determines whether a posted field already has an error.
    /// </summary>
    /// <param name="context">The editor update context.</param>
    /// <param name="key">The full name of the field.</param>
    public static bool HasErrors(UpdateEditorContext context, string key)
        => context.Updater.ModelState.TryGetValue(key, out var entry) && entry.Errors.Count > 0;

    /// <summary>
    /// Copies a stored connection, with the settings the editor doesn't show, such as the size limits a recipe sets.
    /// </summary>
    /// <typeparam name="TConnection">The type of the connection.</typeparam>
    /// <param name="connection">The stored connection, or <see langword="null"/>.</param>
    /// <returns>The copy, or an empty connection.</returns>
    public static TConnection Copy<TConnection>(TConnection connection)
        where TConnection : class, new()
        => connection is null ? new TConnection() : JsonSerializer.Deserialize<TConnection>(JsonSerializer.Serialize(connection));
}
