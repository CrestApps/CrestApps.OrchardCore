using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Gives an agreement's lines (entitlements, purchases, recurring lines and milestones) the ids that notices and bills
/// name them by. A line without one gets one made from what it says. In an import, such as a recipe, it takes the id of the
/// stored line it repeats, so the same import always gives the same ids; added in any other way, it is a new line, though
/// it says the same as one that was removed.
/// </summary>
internal static class AgreementLineIds
{
    /// <summary>
    /// Gives the lines without an id theirs.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="stored">The agreement as it is stored, or <see langword="null"/> for a new one.</param>
    /// <param name="isImport">Whether the lines are imported, so one without an id may be a stored one.</param>
    public static void Assign(Agreement agreement, Agreement stored, bool isImport)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        agreement.Entitlements ??= [];
        agreement.Additions ??= [];
        agreement.Milestones ??= [];

        Assign(agreement.Entitlements, stored?.Entitlements, line => line.Id, (line, id) => line.Id = id, line => line.Kind + "|" + line.Name, isImport, (agreement.ClosedPeriods ?? []).Select(period => period.EntitlementId));
        Assign(agreement.Additions, stored?.Additions, line => line.Id, (line, id) => line.Id = id, line => line.Frequency + "|" + line.ProductId + "|" + line.Description, isImport);
        Assign(agreement.Milestones, stored?.Milestones, line => line.Id, (line, id) => line.Id = id, line => line.Name, isImport);

        foreach (var entitlement in agreement.Entitlements)
        {
            entitlement.Purchases ??= [];
            Assign(
                entitlement.Purchases,
                stored?.Entitlements?.FirstOrDefault(candidate => candidate.Id == entitlement.Id)?.Purchases,
                line => line.Id,
                (line, id) => line.Id = id,
                line => FormattableString.Invariant($"{line.From:yyyy-MM-dd}|{line.To:yyyy-MM-dd}|{line.Amount}"),
                isImport);
        }
    }

    /// <summary>
    /// Makes an id from a text: the same text always gives the same id.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The id.</returns>
    public static string Of(string text)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..12];

    private static void Assign<T>(List<T> lines, List<T> stored, Func<T, string> idOf, Action<T, string> setId, Func<T, string> describe, bool isImport, IEnumerable<string> earlierIds = null)
    {
        var used = lines.Select(idOf).Where(id => !string.IsNullOrWhiteSpace(id)).ToHashSet(StringComparer.Ordinal);

        if (!isImport)
        {
            // Not the id of a line that is or was there.
            used.UnionWith((stored ?? []).Select(idOf).Concat(earlierIds ?? []).Where(id => !string.IsNullOrWhiteSpace(id)));
            stored = null;
        }

        foreach (var line in lines.Where(line => string.IsNullOrWhiteSpace(idOf(line))))
        {
            var text = describe(line);
            var id = (stored ?? []).FirstOrDefault(candidate => !string.IsNullOrWhiteSpace(idOf(candidate))
                && !used.Contains(idOf(candidate))
                && string.Equals(describe(candidate), text, StringComparison.Ordinal)) is { } repeated
                    ? idOf(repeated)
                    : null;

            for (var copy = 1; id is null; copy++)
            {
                var made = Of(text + "|" + copy.ToString(System.Globalization.CultureInfo.InvariantCulture));
                id = used.Contains(made) ? null : made;
            }

            used.Add(id);
            setId(line, id);
        }
    }
}
