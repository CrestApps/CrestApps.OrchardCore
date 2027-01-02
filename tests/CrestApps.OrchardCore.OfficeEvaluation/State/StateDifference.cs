using System.Text.Json.Nodes;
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
    /// Gets the changes, by area and record. A stored document is among them for what its own record of an area doesn't show:
    /// the whole document when no area has it, and otherwise the fields that changed besides those the area shows.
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
        var bySource = changes.ToLookup(change => (change.Area, (change.Kind == RecordChangeKind.Removed ? before : after).GetSourceId(change.Area, change.Id)));

        return new StateDifference([.. changes.Select(change => WithoutShown(change, bySource)).Where(change => change is not null)]);
    }

    /// <summary>
    /// Describes what happened to a record, or returns <see langword="null"/> when nothing did.
    /// </summary>
    internal static RecordChange Compare(string area, string id, JsonObject before, JsonObject after)
        => (before, after) switch
        {
            (null, null) => null,
            (null, _) => new RecordChange(area, id, RecordChangeKind.Added, null, after),
            (_, null) => new RecordChange(area, id, RecordChangeKind.Removed, before, null),
            _ => JsonNode.DeepEquals(before, after) ? null : new RecordChange(area, id, RecordChangeKind.Changed, before, after),
        };

    private static IEnumerable<RecordChange> Compare(string area, CompanyState before, CompanyState after)
        => before[area].Keys.Union(after[area].Keys, StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .Select(id => Compare(area, id, before[area].GetValueOrDefault(id), after[area].GetValueOrDefault(id)))
            .Where(change => change is not null);

    private static RecordChange WithoutShown(RecordChange change, ILookup<(string Area, string SourceId), RecordChange> bySource)
    {
        if (!change.Area.StartsWith(StateCoverage.DocumentsPrefix, StringComparison.Ordinal))
        {
            return change;
        }

        var facts = new HashSet<string>(StringComparer.Ordinal);

        foreach (var shown in StateCoverage.GetShown(change.Area))
        {
            var records = shown.GetKey(change.After ?? change.Before) is { } key ? bySource[(shown.Area, key)].ToList() : [];

            // The area's own record came or went with the document, or one fact of it is the document.
            if (shown.As is null ? change.Kind != RecordChangeKind.Changed && records.Count > 0 : records.Exists(record => record.Fields.Contains(shown.As)))
            {
                return null;
            }

            var visible = records.SelectMany(record => record.Fields).ToHashSet(StringComparer.Ordinal);

            facts.UnionWith(change.Fields.Where(field => shown.GetNames(field).Any(visible.Contains)));
        }

        if (change.Kind != RecordChangeKind.Changed)
        {
            return change;
        }

        List<string> hidden = [.. change.Fields.Where(field => StateCoverage.IsFact(field) && !facts.Contains(field))];

        return hidden.Count == 0 ? null : change with { Fields = hidden };
    }
}
