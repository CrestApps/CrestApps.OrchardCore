namespace CrestApps.OrchardCore.OfficeEvaluation.Results;

/// <summary>
/// What changed between two campaigns. Only tasks that are the same in both, and of which every run was graded in both, are
/// compared, and only those that changed count.
/// </summary>
public sealed record CampaignComparison
{
    /// <summary>
    /// Gets how many tasks are compared.
    /// </summary>
    public int Tasks { get; init; }

    /// <summary>
    /// Gets the tasks that were right every time before and are not any more.
    /// </summary>
    public IReadOnlyList<string> Lost { get; init; } = [];

    /// <summary>
    /// Gets the tasks that are right every time now and were not before.
    /// </summary>
    public IReadOnlyList<string> Gained { get; init; } = [];

    /// <summary>
    /// Gets the tasks that are the same in both and are not compared, because a run of one is not done or says nothing about
    /// the assistant.
    /// </summary>
    public IReadOnlyList<string> Unfinished { get; init; } = [];

    /// <summary>
    /// Gets the chance that as much would have changed if both were equally good.
    /// </summary>
    public double Chance { get; init; }

    /// <summary>
    /// Gets a value indicating whether the difference is more than chance.
    /// </summary>
    public bool IsSignificant => Chance < Statistics.Level;

    /// <summary>
    /// Gets the tools and agents that were changed, added or removed.
    /// </summary>
    public IReadOnlyList<string> ChangedDefinitions { get; init; } = [];

    /// <summary>
    /// Gets what else is different, so that a difference in the score may come from it.
    /// </summary>
    public IReadOnlyList<string> Differences { get; init; } = [];

    /// <summary>
    /// Compares two campaigns.
    /// </summary>
    /// <param name="before">The earlier one.</param>
    /// <param name="after">The later one.</param>
    /// <returns>What changed.</returns>
    public static CampaignComparison Create(CampaignResult before, CampaignResult after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);

        var earlier = before.Tasks.ToDictionary(task => task.Id, StringComparer.Ordinal);
        var same = after.Tasks.Where(task => earlier.TryGetValue(task.Id, out var known) && known.Hash == task.Hash).Select(task => (Before: earlier[task.Id], After: task)).ToList();
        var pairs = same.Where(pair => pair.Before.IsGraded && pair.After.IsGraded).ToList();
        List<string> lost = [.. pairs.Where(pair => pair.Before.IsDone && !pair.After.IsDone).Select(pair => pair.After.Id)];
        List<string> gained = [.. pairs.Where(pair => !pair.Before.IsDone && pair.After.IsDone).Select(pair => pair.After.Id)];

        return new CampaignComparison
        {
            Tasks = pairs.Count,
            Lost = lost,
            Gained = gained,
            Unfinished = [.. same.Except(pairs).Select(pair => pair.After.Id)],
            Chance = Statistics.CompareChanges(lost.Count, gained.Count),
            ChangedDefinitions = [.. GetChanged(before.Campaign.Definitions, after.Campaign.Definitions)],
            Differences = [.. GetDifferences(before, after)],
        };
    }

    private static IEnumerable<string> GetDifferences(CampaignResult before, CampaignResult after)
    {
        var (old, now) = (before.Campaign, after.Campaign);

        if (old.Model != now.Model)
        {
            yield return $"the model ({old.Model}, now {now.Model})";
        }

        if (old.Runs != now.Runs)
        {
            yield return $"how often every task is run ({old.Runs}, now {now.Runs})";
        }

        if (old.Caps != now.Caps)
        {
            yield return "how much a run may use";
        }

        if (old.Company != now.Company || old.Moment != now.Moment)
        {
            yield return "the company";
        }

        if (old.Rules != now.Rules)
        {
            yield return "the rules of the graders";
        }

        foreach (var package in GetChanged(old.Packages, now.Packages))
        {
            yield return $"the package {package}";
        }

        var others = before.Tasks.Select(task => task.Id).Union(after.Tasks.Select(task => task.Id), StringComparer.Ordinal).Count() - before.Tasks.Count(task => after.Tasks.Any(same => same.Id == task.Id && same.Hash == task.Hash));

        if (others > 0)
        {
            yield return $"{others} tasks, which are not compared";
        }
    }

    private static IEnumerable<string> GetChanged(IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after)
        => before.Keys.Union(after.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).Where(name => before.GetValueOrDefault(name) != after.GetValueOrDefault(name))
            .Select(name => !before.ContainsKey(name) ? $"{name} (new)" : !after.ContainsKey(name) ? $"{name} (gone)" : name);
}
