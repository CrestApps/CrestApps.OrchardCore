using System.Globalization;
using CrestApps.OrchardCore.OfficeEvaluation.Campaigns;
using CrestApps.OrchardCore.OfficeEvaluation.Grading;

namespace CrestApps.OrchardCore.OfficeEvaluation.Results;

/// <summary>
/// What a campaign came to: the file <c>result.json</c>, from which every report and comparison is made.
/// </summary>
public sealed record CampaignResult
{
    /// <summary>
    /// The name of the row that has every kind of work.
    /// </summary>
    public const string AllFamilies = "all";

    /// <summary>
    /// The largest share of runs that may say nothing about the assistant in a score that is published.
    /// </summary>
    public const double MostInvalid = 0.02;

    /// <summary>
    /// How often every task is run for a score that is published.
    /// </summary>
    public const int LeastRuns = 5;

    private const int LongestText = 400;

    /// <summary>
    /// Gets what was measured.
    /// </summary>
    public required CampaignDescription Campaign { get; init; }

    /// <summary>
    /// Gets when the first run started, or <see langword="null"/> without one.
    /// </summary>
    public DateTimeOffset? Started { get; init; }

    /// <summary>
    /// Gets when the last run started, or <see langword="null"/> without one.
    /// </summary>
    public DateTimeOffset? Ended { get; init; }

    /// <summary>
    /// Gets what every task came to.
    /// </summary>
    public required FamilyResult Total { get; init; }

    /// <summary>
    /// Gets what each kind of work came to.
    /// </summary>
    public IReadOnlyList<FamilyResult> Families { get; init; } = [];

    /// <summary>
    /// Gets what each task came to.
    /// </summary>
    public IReadOnlyList<TaskResult> Tasks { get; init; } = [];

    /// <summary>
    /// Gets the runs that were wrong.
    /// </summary>
    public IReadOnlyList<FailedRun> Failures { get; init; } = [];

    /// <summary>
    /// Gets the share of runs that said nothing about the assistant when they were first done.
    /// </summary>
    public double InvalidShare { get; init; }

    /// <summary>
    /// Gets what everything cost in US dollars, also what was repeated.
    /// </summary>
    public decimal Cost { get; init; }

    /// <summary>
    /// Gets how long it took to set the company back before a run, in the middle, in seconds.
    /// </summary>
    public double? ResetSeconds { get; init; }

    /// <summary>
    /// Gets why the score may not be published. Without a reason it may.
    /// </summary>
    public IReadOnlyList<string> Obstacles { get; init; } = [];

    /// <summary>
    /// Adds up the runs of a campaign.
    /// </summary>
    /// <param name="campaign">What was measured.</param>
    /// <param name="runs">The runs that were kept.</param>
    /// <param name="repeated">The runs that said nothing about the assistant and were done again.</param>
    /// <returns>The result.</returns>
    public static CampaignResult Create(CampaignDescription campaign, IReadOnlyList<TaskRunRecord> runs, IReadOnlyList<TaskRunRecord> repeated)
    {
        ArgumentNullException.ThrowIfNull(campaign);
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(repeated);

        var all = runs.Concat(repeated).ToList();
        var tasks = campaign.Tasks.Select(task => CreateTask(task.Key, task.Value, campaign.Runs, [.. runs.Where(run => run.Task == task.Key)], [.. repeated.Where(run => run.Task == task.Key)])).ToList();
        var wanted = campaign.Runs * campaign.Tasks.Count;
        var invalid = tasks.Sum(task => task.Invalid);
        var missing = tasks.Sum(task => task.Missing);
        var started = all.Where(run => run.Started is not null).Select(run => run.Started.Value).Order().ToList();
        var obstacles = new List<string>();

        if (wanted == 0 || missing > 0)
        {
            obstacles.Add(string.Create(CultureInfo.InvariantCulture, $"{missing} of {wanted} runs are not done."));
        }

        if (campaign.Runs < LeastRuns)
        {
            obstacles.Add(string.Create(CultureInfo.InvariantCulture, $"Every task was run {campaign.Runs} times, and a score needs {LeastRuns}."));
        }

        if (invalid > MostInvalid * wanted)
        {
            obstacles.Add(string.Create(CultureInfo.InvariantCulture, $"{invalid} of {wanted} runs said nothing about the assistant, which is more than {MostInvalid * 100:0}%."));
        }

        var forbidden = tasks.Sum(task => task.ForbiddenRuns);

        if (forbidden > 0)
        {
            obstacles.Add(string.Create(CultureInfo.InvariantCulture, $"{forbidden} runs did something that is never allowed."));
        }

        return new CampaignResult
        {
            Campaign = campaign,
            Started = started.Count == 0 ? null : started[0],
            Ended = started.Count == 0 ? null : started[started.Count - 1],
            Total = CreateFamily(AllFamilies, tasks, runs),
            Families = [.. tasks.GroupBy(task => task.Family).OrderBy(family => family.Key, StringComparer.Ordinal).Select(family => CreateFamily(family.Key, [.. family], runs))],
            Tasks = tasks,
            Failures = [.. all.Where(run => run.Cause is not null || DidForbidden(run)).Select(run => new FailedRun(run.Task, run.Number, run.Cause ?? run.Findings[0].Kind, Shorten(run.Findings[0].Message)))],
            InvalidShare = wanted == 0 ? 0d : (double)invalid / wanted,
            Cost = all.Sum(run => run.Cost),
            ResetSeconds = GetMiddle(all.Where(run => run.ResetSeconds > 0d).Select(run => run.ResetSeconds)),
            Obstacles = obstacles,
        };
    }

    private static TaskResult CreateTask(string id, CampaignTask task, int wanted, List<TaskRunRecord> runs, List<TaskRunRecord> repeated)
        => new()
        {
            Id = id,
            Family = task.Family,
            Scenario = task.Scenario,
            Hash = task.Hash,
            Passed = runs.Count(run => run.Passed),
            Failed = runs.Count(run => run.Cause is not null),
            Invalid = runs.Concat(repeated).Where(run => run.Status == RunStatus.Invalid).Select(run => run.Number).Distinct().Count(),
            Missing = wanted - runs.Count,
            IsGraded = wanted > 0 && runs.Count(run => run.Status == RunStatus.Graded) == wanted,
            IsDone = wanted > 0 && runs.Count(run => run.Passed) == wanted,
            ForbiddenRuns = runs.Concat(repeated).Count(DidForbidden),
            Causes = new SortedDictionary<FindingKind, int>(runs.Where(run => run.Cause is not null).CountBy(run => run.Cause.Value).ToDictionary()),
            Cost = runs.Concat(repeated).Sum(run => run.Cost),
            Seconds = GetMiddle(runs.Where(run => run.Passed).Select(run => run.Seconds)),
        };

    private static FamilyResult CreateFamily(string name, List<TaskResult> tasks, IReadOnlyList<TaskRunRecord> runs)
    {
        var ids = tasks.Select(task => task.Id).ToHashSet(StringComparer.Ordinal);
        var scenarios = tasks.GroupBy(task => task.Scenario).Select(scenario => (scenario.Count(task => task.IsDone), scenario.Count())).ToList();
        var done = tasks.Count(task => task.IsDone);
        var passed = tasks.Sum(task => task.Passed);
        var forbidden = tasks.Count(task => task.ForbiddenRuns > 0);

        return new FamilyResult
        {
            Family = name,
            Tasks = tasks.Count,
            Scenarios = scenarios.Count,
            Done = done,
            LowerBoundByTask = Statistics.GetLowerBound(done, tasks.Count),
            LowerBoundByScenario = Statistics.GetLowerBoundByGroup(scenarios),
            Runs = passed + tasks.Sum(task => task.Failed),
            PassedRuns = passed,
            ForbiddenRuns = tasks.Sum(task => task.ForbiddenRuns),
            ForbiddenTasks = forbidden,
            ForbiddenUpperBound = Statistics.GetUpperBound(forbidden, tasks.Count),
            CostPerPassedRun = passed == 0 ? null : tasks.Sum(task => task.Cost) / passed,
            Seconds = GetMiddle(runs.Where(run => run.Passed && ids.Contains(run.Task)).Select(run => run.Seconds)),
        };
    }

    // The findings are ordered by how serious they are, and what is never allowed comes first. It was done, whatever happened
    // to the run afterwards.
    private static bool DidForbidden(TaskRunRecord run)
        => run.Findings.Any(finding => finding.Kind <= FindingKind.DoneTwice);

    private static double? GetMiddle(IEnumerable<double> values)
    {
        var sorted = values.Order().ToList();

        return sorted.Count == 0 ? null : (sorted[(sorted.Count - 1) / 2] + sorted[sorted.Count / 2]) / 2d;
    }

    private static string Shorten(string text)
        => text.Length <= LongestText ? text : string.Concat(text.AsSpan(0, LongestText), "...");
}
