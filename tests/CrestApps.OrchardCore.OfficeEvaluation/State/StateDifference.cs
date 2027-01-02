using CrestApps.OrchardCore.ReferenceCompany;

namespace CrestApps.OrchardCore.OfficeEvaluation.State;

/// <summary>
/// Everything that is different in a company after a run.
/// </summary>
public sealed class StateDifference
{
    private StateDifference(IReadOnlyList<RecordChange> changes)
        => Changes = changes;

    /// <summary>
    /// Gets the changes, by area and record.
    /// </summary>
    public IReadOnlyList<RecordChange> Changes { get; }

    /// <summary>
    /// Compares two states that were read in the same way.
    /// </summary>
    /// <param name="before">The state before the run.</param>
    /// <param name="after">The state after it.</param>
    /// <returns>The difference.</returns>
    public static StateDifference Between(CompanyState before, CompanyState after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var changes = before.Areas.Union(after.Areas, StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .SelectMany(area => Compare(area, before, after))
            .ToList();
        var counts = changes.CountBy(change => change.Area).ToDictionary(StringComparer.Ordinal);

        // A document that an area shows is left out when the area shows its change. When more documents changed than the area
        // shows, something changed that the area doesn't read, and that is reported as it is stored.
        return new StateDifference([.. changes.Where(change => StateCoverage.GetArea(change.Area) is not { } area || counts.GetValueOrDefault(area) < counts[change.Area])]);
    }

    private static IEnumerable<RecordChange> Compare(string area, CompanyState before, CompanyState after)
    {
        foreach (var id in before[area].Keys.Union(after[area].Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            var was = before[area].GetValueOrDefault(id);
            var isNow = after[area].GetValueOrDefault(id);

            if (was is null)
            {
                yield return new RecordChange(area, id, RecordChangeKind.Added, null, isNow);
            }
            else if (isNow is null)
            {
                yield return new RecordChange(area, id, RecordChangeKind.Removed, was, null);
            }
            else if (!System.Text.Json.Nodes.JsonNode.DeepEquals(was, isNow))
            {
                yield return new RecordChange(area, id, RecordChangeKind.Changed, was, isNow);
            }
        }
    }
}
