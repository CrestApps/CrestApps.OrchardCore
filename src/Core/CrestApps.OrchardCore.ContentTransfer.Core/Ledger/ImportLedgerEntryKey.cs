using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.ContentTransfer.Ledger;

/// <summary>
/// Computes the unique key of a ledger entry. A hash is compared the same way by every database, whatever its collation
/// does with upper and lower case, and it fits in an index however long the outside id is.
/// </summary>
public static class ImportLedgerEntryKey
{
    /// <summary>
    /// The length of a key.
    /// </summary>
    public const int Length = 64;

    /// <summary>
    /// Computes the key.
    /// </summary>
    /// <param name="key">The outside record.</param>
    /// <param name="dryRunId">The dry run the entry belongs to, or <see langword="null"/> for an entry of the real runs.</param>
    /// <returns>The key.</returns>
    public static string Compute(ExternalRecordKey key, string dryRunId)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{dryRunId}\0{key.Source}\0{key.Kind}\0{key.Id}")));
}
