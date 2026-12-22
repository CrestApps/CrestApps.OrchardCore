using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.TenantHierarchy.Core;

/// <summary>
/// Compares the records child tenants belong to. The kind compares without case, as the record directory reads it; the
/// identifier compares exactly.
/// </summary>
internal static class OwnerReference
{
    /// <summary>
    /// Returns whether two references name the same record.
    /// </summary>
    /// <param name="first">The first reference.</param>
    /// <param name="second">The second reference.</param>
    public static bool AreSame(RecordRef first, RecordRef second)
        => first.IsEmpty || second.IsEmpty
            ? first.IsEmpty && second.IsEmpty
            : string.Equals(first.Kind, second.Kind, StringComparison.OrdinalIgnoreCase) && string.Equals(first.Id, second.Id, StringComparison.Ordinal);

    /// <summary>
    /// Returns the kind of a record the way the index stores it, so a query finds it however it was spelled.
    /// </summary>
    /// <param name="owner">The reference.</param>
    /// <returns>The kind in lowercase, or <see langword="null"/> when the reference is empty.</returns>
    public static string GetKindKey(RecordRef owner)
        => owner.IsEmpty ? null : owner.Kind.ToLowerInvariant();
}
