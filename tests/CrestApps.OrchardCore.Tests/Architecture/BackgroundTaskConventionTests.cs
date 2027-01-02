using System.Text.RegularExpressions;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// How often background work runs and how a background task holds its lock decide the load a site carries (see CQ-5 in
/// <c>docs/engineering/review-2026-11/04-code-quality.md</c>).
/// <para>
/// The few background tasks that are left state <c>LockTimeout</c> and <c>LockExpiration</c>; a job has to, because
/// <c>ExclusiveJob.LockExpiration</c> is abstract. The number of jobs and tasks that run every minute only goes down: each
/// one opens a shell scope per tenant per minute, and each run of a job is stored.
/// </para>
/// </summary>
public sealed partial class BackgroundTaskConventionTests
{
    // The key of the one entry below, which writes it out because ./tests/lower-ratchets.ps1 finds an entry by its text.
    private const string EveryMinuteSchedules = "jobs and tasks that run every minute";

    /// <summary>
    /// The number of jobs and background tasks scheduled every minute. Lower it when one moves to a slower schedule or
    /// merges into another; never raise it.
    /// </summary>
    private static readonly Dictionary<string, int> _knownEveryMinuteSchedules = new(StringComparer.Ordinal)
    {
        ["jobs and tasks that run every minute"] = 51,
    };

    private static readonly Lazy<List<BackgroundTaskDeclaration>> _tasks = new(ScanSources);

    [Fact]
    public void EveryBackgroundTask_StatesItsLockTimeoutAndExpiration()
    {
        // Arrange
        var missing = _tasks.Value
            .Where(task => !task.HasLockTimeout || !task.HasLockExpiration)
            .Select(task => $"{task.RelativePath}: {task.Name} sets no {(task.HasLockTimeout ? "LockExpiration" : task.HasLockExpiration ? "LockTimeout" : "LockTimeout or LockExpiration")}")
            .ToList();

        // Assert
        Assert.NotEmpty(_tasks.Value);
        Assert.True(missing.Count == 0, Ratchet.BuildMessage(
            "These background tasks leave their lock to the defaults. Set LockTimeout (how long another node waits) and LockExpiration (when a crashed node's lock is released) on the [BackgroundTask] attribute:",
            missing));
    }

    [Fact]
    public void EveryMinuteSchedules_OnlyGoDown()
    {
        // Arrange
        var everyMinute = _tasks.Value.Where(task => task.RunsEveryMinute).Select(task => $"{task.RelativePath}: {task.Name}")
            .Concat(ScanJobSchedules())
            .ToList();
        var known = _knownEveryMinuteSchedules.GetValueOrDefault(EveryMinuteSchedules);

        // Assert
        Assert.True(everyMinute.Count <= known, Ratchet.BuildMessage(
            $"{everyMinute.Count} jobs and background tasks run every minute, more than the {known} recorded. Run the new one less often, or merge it into a job that already runs:",
            everyMinute));

        Ratchet.AssertNothingStale(
            new Dictionary<string, int> { [EveryMinuteSchedules] = everyMinute.Count },
            _knownEveryMinuteSchedules,
            $"{nameof(BackgroundTaskConventionTests)}.{nameof(_knownEveryMinuteSchedules)}");
    }

    [Theory]
    [InlineData("[BackgroundTask(Title = \"A\", Schedule = \"* * * * *\", LockTimeout = 3_000, LockExpiration = 30_000)]\npublic sealed class ATask : IBackgroundTask", true, true, true)]
    [InlineData("[BackgroundTask(\n    Title = \"B\",\n    Schedule = \"*/5 * * * *\",\n    Description = \"Runs (sometimes).\")]\ninternal sealed class BTask : IBackgroundTask", false, false, false)]
    [InlineData("[BackgroundTask(Schedule = \"* * * * *\", LockTimeout = 1_000)]\npublic class CTask : IBackgroundTask", true, false, true)]
    public void Read_FindsTheScheduleAndTheLockSettings(string source, bool hasLockTimeout, bool hasLockExpiration, bool everyMinute)
    {
        // Act
        var task = Assert.Single(Read("test.cs", source));

        // Assert
        Assert.Equal(hasLockTimeout, task.HasLockTimeout);
        Assert.Equal(hasLockExpiration, task.HasLockExpiration);
        Assert.Equal(everyMinute, task.RunsEveryMinute);
    }

    // A file that describes two such jobs is listed twice.
    private static IEnumerable<string> ScanJobSchedules()
        => Ratchet.EnumerateFiles("src")
            .SelectMany(file => JobSchedule().Matches(Ratchet.ReadAllText(file))
                .Where(match => EveryMinute().IsMatch(match.Groups["schedule"].Value))
                .Select(_ => file.RelativePath));

    private static List<BackgroundTaskDeclaration> ScanSources()
    {
        var tasks = new List<BackgroundTaskDeclaration>();

        foreach (var file in Ratchet.EnumerateFiles("src"))
        {
            var source = Ratchet.ReadAllText(file);

            if (source.Contains("[BackgroundTask", StringComparison.Ordinal))
            {
                tasks.AddRange(Read(file.RelativePath, source));
            }
        }

        return tasks;
    }

    private static IEnumerable<BackgroundTaskDeclaration> Read(string relativePath, string source)
    {
        var code = CSharpSourceMask.Comments(source);
        var masked = CSharpSourceMask.CommentsAndLiterals(source);

        foreach (Match attribute in BackgroundTaskAttribute().Matches(masked))
        {
            var open = attribute.Index + attribute.Length - 1;
            var close = CSharpSourceMask.FindClosing(masked, open);
            var arguments = masked[(open + 1)..close];
            var schedule = ScheduleArgument().Match(code, open, close - open);
            var name = ClassName().Match(masked, close);

            yield return new BackgroundTaskDeclaration(
                relativePath,
                name.Success ? name.Groups["name"].Value : "?",
                LockTimeout().IsMatch(arguments),
                LockExpiration().IsMatch(arguments),
                schedule.Success && EveryMinute().IsMatch(schedule.Groups["schedule"].Value));
        }
    }

    [GeneratedRegex(@"\[\s*BackgroundTask\s*\(")]
    private static partial Regex BackgroundTaskAttribute();

    [GeneratedRegex(@"\bSchedule\s*=\s*""(?<schedule>[^""]*)""")]
    private static partial Regex ScheduleArgument();

    [GeneratedRegex(@"\bjob\.Schedule\s*=\s*""(?<schedule>[^""]*)""")]
    private static partial Regex JobSchedule();

    [GeneratedRegex(@"^\s*\*\s+\*\s+\*\s+\*\s+\*\s*$")]
    private static partial Regex EveryMinute();

    [GeneratedRegex(@"\bLockTimeout\s*=")]
    private static partial Regex LockTimeout();

    [GeneratedRegex(@"\bLockExpiration\s*=")]
    private static partial Regex LockExpiration();

    [GeneratedRegex(@"\bclass\s+(?<name>\w+)")]
    private static partial Regex ClassName();

    private sealed record BackgroundTaskDeclaration(string RelativePath, string Name, bool HasLockTimeout, bool HasLockExpiration, bool RunsEveryMinute);
}
