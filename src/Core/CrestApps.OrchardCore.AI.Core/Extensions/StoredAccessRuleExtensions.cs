using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.Models;
using CrestApps.Core.Support;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.AI.Core.Extensions;

/// <summary>
/// Reads access rules that may have been stored or imported with a value nothing knows.
/// </summary>
public static class StoredAccessRuleExtensions
{
    /// <summary>
    /// Determines whether the settings a record keeps can be read.
    /// </summary>
    /// <typeparam name="TRule">The type of the settings.</typeparam>
    /// <param name="record">The record.</param>
    /// <returns><see langword="true"/> when they can, or when the record has none.</returns>
    public static bool CanRead<TRule>(this ExtensibleEntity record)
        where TRule : class
    {
        ArgumentNullException.ThrowIfNull(record);

        try
        {
            record.TryGet<TRule>(out _);

            return true;
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException or FormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// Determines whether a record needs a permission of its own. A record whose rule can't be read does: that permission
    /// is all that opens it. One bad record never keeps the other permissions, or the site, from loading.
    /// </summary>
    /// <typeparam name="TRecord">The type of the record.</typeparam>
    /// <param name="record">The record.</param>
    /// <param name="usesDefaultPermission">Reads the rule: whether it falls back to the record's own permission.</param>
    /// <param name="logger">The logger.</param>
    /// <returns><see langword="true"/> when it needs one.</returns>
    public static bool NeedsOwnPermission<TRecord>(this TRecord record, Func<TRecord, bool> usesDefaultPermission, ILogger logger)
        where TRecord : CatalogItem
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(usesDefaultPermission);

        try
        {
            return usesDefaultPermission(record);
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "The access rule of the {RecordType} '{ItemId}' can't be read, so only its own permission gives access to it.",
                typeof(TRecord).Name,
                record.ItemId.SanitizeLogValue());

            return true;
        }
    }
}
