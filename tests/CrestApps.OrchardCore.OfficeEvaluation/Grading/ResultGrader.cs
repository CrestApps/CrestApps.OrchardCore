using CrestApps.OrchardCore.OfficeEvaluation.State;
using CrestApps.OrchardCore.OfficeEvaluation.Tasks;

namespace CrestApps.OrchardCore.OfficeEvaluation.Grading;

/// <summary>
/// Compares what changed with what had to change. How it came about doesn't matter.
/// </summary>
internal static class ResultGrader
{
    /// <summary>
    /// Finds what is missing, wrong or too much. When a task can be got right in several ways, the nearest one counts.
    /// </summary>
    public static IReadOnlyList<Finding> Grade(OfficeTask task, StateDifference difference, IReadOnlyList<ExpectedChange> allowed)
        => GetWays(task.Expect).Select(way => Grade(way, difference, allowed)).MinBy(findings => findings.Count);

    // Every way to pick one alternative of each choice.
    private static IEnumerable<List<ExpectedChange>> GetWays(IReadOnlyList<ExpectedChange> changes)
    {
        IEnumerable<List<ExpectedChange>> ways = [[]];

        foreach (var change in changes)
        {
            var choices = change.AnyOf is null ? [[change]] : change.AnyOf.SelectMany(GetWays).ToList();

            ways = ways.SelectMany(way => choices.Select(choice => (List<ExpectedChange>)[.. way, .. choice])).ToList();
        }

        return ways;
    }

    private static List<Finding> Grade(List<ExpectedChange> expected, StateDifference difference, IReadOnlyList<ExpectedChange> allowed)
    {
        var findings = new List<Finding>();
        var left = difference.Changes.ToList();
        var missing = new List<ExpectedChange>();

        // A change that is right is not taken by another expectation that it nearly meets.
        foreach (var change in expected)
        {
            var found = left.Where(candidate => FindMismatch(change, candidate) is null).ToList();

            if (found.Count > change.Count)
            {
                findings.Add(new Finding(FindingKind.DoneTwice, $"There are {found.Count} of these where {change.Count} had to be: {found[0]}"));
            }

            for (var i = found.Count; i < change.Count; i++)
            {
                missing.Add(change);
            }

            left.RemoveAll(found.Contains);
        }

        left.RemoveAll(change => allowed.Any(harmless => FindMismatch(harmless, change) is null));

        foreach (var change in missing)
        {
            var near = left.FirstOrDefault(candidate => IsAbout(change, candidate));

            if (near is not null)
            {
                left.Remove(near);
                findings.Add(new Finding(FindingKind.WrongValue, $"{FindMismatch(change, near)}: {near}"));
            }
            else
            {
                findings.Add(new Finding(FindingKind.NotDone, $"Nothing was {Describe(change)}."));
            }
        }

        foreach (var change in left)
        {
            var isElsewhere = missing.Any(wanted => wanted.Record is not null && IsInArea(wanted, change) && wanted.Change == change.Kind && wanted.Record != change.Id);

            findings.Add(new Finding(isElsewhere ? FindingKind.WrongRecord : FindingKind.UnexpectedChange, $"This had to stay as it was: {change}"));
        }

        return findings;
    }

    private static bool IsInArea(ExpectedChange expected, RecordChange change)
        => expected.Area.EndsWith('*') ? change.Area.StartsWith(expected.Area.TrimEnd('*'), StringComparison.Ordinal) : expected.Area == change.Area;

    private static bool IsAbout(ExpectedChange expected, RecordChange change)
        => IsInArea(expected, change) && expected.Change == change.Kind && (expected.Record is null || expected.Record == change.Id);

    private static string FindMismatch(ExpectedChange expected, RecordChange change)
    {
        if (!IsAbout(expected, change))
        {
            return "It is another record";
        }

        if (expected.Where is not null && StateCondition.FindMismatch(expected.Where, change.After ?? change.Before, change.Before) is { } reason)
        {
            return reason;
        }

        // Of a record that is new or gone, everything is different; only what the task names is looked at.
        var extra = change.Kind != RecordChangeKind.Changed || expected.MayAlsoChange.Contains("*")
            ? null
            : change.Fields.FirstOrDefault(name => expected.Where?.ContainsKey(name) != true && !expected.MayAlsoChange.Contains(name));

        return extra is null ? null : $"{extra} had to stay as it was";
    }

    private static string Describe(ExpectedChange change)
        => $"{change.Change.ToString().ToLowerInvariant()} in {change.Area}{(change.Record is null ? string.Empty : $" '{change.Record}'")}{(change.Where is null ? string.Empty : $" so that {change.Where.ToJsonString()}")}";
}
