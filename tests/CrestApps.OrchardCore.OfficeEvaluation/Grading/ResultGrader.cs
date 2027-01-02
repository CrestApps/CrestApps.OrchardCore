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
        var (left, missing) = Assign(expected, difference.Changes);

        left.RemoveAll(change => allowed.Any(harmless => Fits(harmless, change)));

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
            if (expected.Any(wanted => FindMismatch(wanted, change) is null))
            {
                findings.Add(new Finding(FindingKind.DoneTwice, $"There is one more of these than there had to be: {change}"));

                continue;
            }

            var isElsewhere = missing.Any(wanted => wanted.Record is not null && ExpectedChange.IsInArea(wanted.Area, change.Area) && wanted.Change == change.Kind && wanted.Record != change.Id);

            findings.Add(new Finding(isElsewhere ? FindingKind.WrongRecord : FindingKind.UnexpectedChange, $"This had to stay as it was: {change}"));
        }

        return findings;
    }

    // Gives every expectation as many changes as it wants, each to one expectation only, so that as many as possible are met:
    // one that fits two of them goes where nothing else fits.
    private static (List<RecordChange> Left, List<ExpectedChange> Missing) Assign(List<ExpectedChange> expected, IReadOnlyList<RecordChange> changes)
    {
        var wanted = expected.SelectMany(change => Enumerable.Repeat(change, change.Count)).ToList();
        var takenBy = new Dictionary<RecordChange, int>(ReferenceEqualityComparer.Instance);
        var missing = new List<ExpectedChange>();

        for (var i = 0; i < wanted.Count; i++)
        {
            if (!Take(i, new HashSet<RecordChange>(ReferenceEqualityComparer.Instance)))
            {
                missing.Add(wanted[i]);
            }
        }

        return ([.. changes.Where(change => !takenBy.ContainsKey(change))], missing);

        bool Take(int index, HashSet<RecordChange> seen)
        {
            foreach (var change in changes)
            {
                if (FindMismatch(wanted[index], change) is null && seen.Add(change) && (!takenBy.TryGetValue(change, out var other) || Take(other, seen)))
                {
                    takenBy[change] = index;

                    return true;
                }
            }

            return false;
        }
    }

    private static bool IsAbout(ExpectedChange expected, RecordChange change)
        => ExpectedChange.IsInArea(expected.Area, change.Area) && expected.Change == change.Kind && (expected.Record is null || expected.Record == change.Id);

    /// <summary>
    /// Whether a change is one that was described.
    /// </summary>
    internal static bool Fits(ExpectedChange expected, RecordChange change)
        => FindMismatch(expected, change) is null;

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
