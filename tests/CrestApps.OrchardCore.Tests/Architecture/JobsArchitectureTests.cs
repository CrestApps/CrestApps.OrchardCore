using System.Reflection;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Jobs;
using NCrontab;
using OrchardCore.Modules;
using ManifestFeatureAttribute = OrchardCore.Modules.Manifest.FeatureAttribute;
using ModuleAttribute = OrchardCore.Modules.Manifest.ModuleAttribute;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Work that a tenant has to do once is a job (<see cref="ExclusiveJob"/>), which Orchard Core runs on one server and
/// records under <b>Tools</b> > <b>Jobs</b>. A background task runs on every server, so each one that is left has a reason.
/// </summary>
public sealed class JobsArchitectureTests
{
    private const string PerServer = "It looks after something each server has of its own.";
    private const string LiveCalls = "Live calls depend on it. The run of a job that dies with its server holds back the next ones for minutes, and a caller can't wait that long.";
    private const string OneTimeUpgrade = "It upgrades existing data once and then stays idle. As a job it would record runs forever.";
    private const string OnDemandUpgrade = "It works through what an upgrade or a change asked for, a batch at a time, and is idle the rest of the time. As a job it would record runs forever.";

    private static readonly Dictionary<string, string> _backgroundTasks = new(StringComparer.Ordinal)
    {
        ["ContentTransferUploadCleanupBackgroundTask"] = PerServer,
        ["SoftPhoneHealthCanaryBackgroundTask"] = PerServer,
        ["AgentAvailabilityRecoveryBackgroundTask"] = LiveCalls,
        ["AgentSessionCleanupBackgroundTask"] = LiveCalls,
        ["AsteriskInboundReconciliationBackgroundTask"] = LiveCalls,
        ["CallbackDispatchBackgroundTask"] = LiveCalls,
        ["DialerPacingBackgroundTask"] = LiveCalls,
        ["DirectRingTimeoutBackgroundTask"] = LiveCalls,
        ["OrphanedActivityRecoveryBackgroundTask"] = LiveCalls,
        ["OutboxDispatchBackgroundTask"] = LiveCalls,
        ["ProviderCallStateReconciliationBackgroundTask"] = LiveCalls,
        ["ProviderCommandRecoveryBackgroundTask"] = LiveCalls,
        ["ProviderWebhookInboxBackgroundTask"] = LiveCalls,
        ["QueueTreatmentBackgroundTask"] = LiveCalls,
        ["ReservationExpiryBackgroundTask"] = LiveCalls,
        ["SecureCaptureExpiryBackgroundTask"] = LiveCalls,
        ["SecurePauseAutoResumeBackgroundTask"] = LiveCalls,
        ["TelephonyInteractionReconciliationBackgroundTask"] = LiveCalls,
        ["ActivityDialerProfileIndexBackfillBackgroundTask"] = OneTimeUpgrade,
        ["ContactPhoneNumberIndexBackfillBackgroundTask"] = OneTimeUpgrade,
        ["DialerDecisionIndexBackfillBackgroundTask"] = OneTimeUpgrade,
        ["QueueItemDialerProfileIndexBackfillBackgroundTask"] = OneTimeUpgrade,
        ["LeadImportBackfillBackgroundTask"] = OneTimeUpgrade,
        ["ResumableStepsBackgroundTask"] = OnDemandUpgrade,
        ["SharedAgentSkillsBackfillBackgroundTask"] = OneTimeUpgrade,
        ["TimeClockTrackerBackfillBackgroundTask"] = OneTimeUpgrade,
    };

    private static readonly Regex _backgroundTaskRegex = new(@"\bclass\s+(?<name>\w+)[^{;]*?:[^{;]*\bIBackgroundTask\b", RegexOptions.Compiled);

    private static readonly Regex _replacementRegex = new(@"\.ReplaceBackgroundTask\((?:\w+\.)*(?<job>\w+)\.Name, ""(?<task>[^""]+)""\)", RegexOptions.Compiled);

    private static readonly Regex _helperRegex = new(@"^    public static IServiceCollection (?<name>\w+)[^\n]*\([^\n]*this IServiceCollection.*?^    \}", RegexOptions.Compiled | RegexOptions.Multiline | RegexOptions.Singleline);

    private static readonly Regex _namespaceRegex = new(@"^namespace (?<name>[\w.]+)", RegexOptions.Multiline);
    private static readonly Regex _classRegex = new(@"^(?:public|internal)\s[^\n]*\bclass\s+(?<name>\w+)", RegexOptions.Compiled | RegexOptions.Multiline);

    private static readonly Regex _dateInAttributeRegex = new(@"=\s*""[^""<>]*@\(?\(?await\s+DisplayAsync\(\s*await\s+New\.(DateTime|TimeSpan)\b", RegexOptions.Compiled);

    [Fact]
    public void EveryBackgroundTask_HasAReasonNotToBeAJob()
    {
        // Arrange & Act
        var tasks = SourceFiles("src", "*.cs")
            .SelectMany(file => FindBackgroundTasks(file.Text))
            .ToHashSet(StringComparer.Ordinal);

        // Assert
        Assert.NotEmpty(tasks);
        Assert.True(
            tasks.IsSubsetOf(_backgroundTasks.Keys),
            $"These background tasks run on every server: {string.Join(", ", tasks.Except(_backgroundTasks.Keys))}. Write a job instead, deriving from {nameof(ExclusiveJob)}, or add the reason why it can't be one to this test.");
        Assert.True(
            _backgroundTasks.Keys.All(tasks.Contains),
            $"These background tasks no longer exist, so remove them from this test: {string.Join(", ", _backgroundTasks.Keys.Except(tasks))}.");
    }

    [Fact]
    public void EveryReplacedBackgroundTask_BelongsToOneJob_AndIsGone()
    {
        // Arrange & Act
        var files = SourceFiles("src", "*.cs").Select(file => file.Text).ToList();
        var replacements = files
            .SelectMany(text => _replacementRegex.Matches(text).Select(match => (Job: match.Groups["job"].Value, Task: match.Groups["task"].Value)))
            .ToList();
        var tasks = files
            .SelectMany(text => FindBackgroundTasks(text).Select(name => $"{_namespaceRegex.Match(text).Groups["name"].Value}.{name}"))
            .ToHashSet(StringComparer.Ordinal);

        // Assert
        Assert.True(replacements.Count >= 124, $"Only {replacements.Count} jobs name the background task they replaced. Without it, a task that a site had turned off runs again after the upgrade.");
        Assert.Equal(replacements.Count, replacements.Select(replacement => replacement.Job).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(replacements.Count, replacements.Select(replacement => replacement.Task).Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(replacements, replacement => tasks.Contains(replacement.Task));
    }

    [Fact]
    public void EveryJobSchedule_IsOneOrchardCoreCanRead()
    {
        // Arrange & Act
        var schedules = SourceFiles("src", "*Job.cs")
            .SelectMany(file => Regex.Matches(file.Text, @"job\.Schedule = ""(?<cron>[^""]+)""").Select(match => match.Groups["cron"].Value))
            .ToList();

        // Assert
        Assert.True(schedules.Count > 100, $"Only {schedules.Count} schedules were found.");
        Assert.All(schedules, schedule => Assert.NotNull(CrontabSchedule.TryParse(schedule)));
        Assert.Equal([2, 7, 12], CrontabSchedule.Parse("2-59/5 * * * *").GetNextOccurrences(DateTime.UnixEpoch, DateTime.UnixEpoch.AddMinutes(15)).Select(time => time.Minute));
    }

    [Fact]
    public void EveryFeatureThatRegistersAJob_DependsOnTheJobsFeature()
    {
        // Arrange
        var registrations = FindRegistrations();
        var missing = new List<string>();
        var checkedCount = 0;

        // Act
        foreach (var (module, startup) in registrations)
        {
            var assembly = Assembly.Load(new AssemblyName(module));
            var type = assembly.GetType(startup, throwOnError: true);
            var featureId = type.GetCustomAttribute<FeatureAttribute>()?.FeatureName ?? module;
            var features = assembly.GetCustomAttributes<ManifestFeatureAttribute>();
            var feature = features.SingleOrDefault(feature => feature is not ModuleAttribute && feature.Id == featureId)
                ?? features.Single(feature => feature.GetType() == typeof(ModuleAttribute));

            checkedCount++;

            if (!feature.Dependencies.Contains(OrchardCoreFeatureIds.Jobs, StringComparer.OrdinalIgnoreCase))
            {
                missing.Add($"{featureId} ({startup})");
            }
        }

        // Assert
        Assert.True(checkedCount > 50, $"Only {checkedCount} startups that register a job were found, so the guard would pass vacuously.");
        Assert.True(
            missing.Count == 0,
            $"These features register a job but don't depend on {OrchardCoreFeatureIds.Jobs}, so the job never runs: {string.Join(", ", missing)}. Add OrchardCoreFeatureIds.Jobs to their dependencies in Manifest.cs.");
    }

    [Fact]
    public void Views_DoNotRenderDateShapesInsideAnAttribute()
    {
        // Arrange & Act
        var views = SourceFiles("src", "*.cshtml").ToList();
        var violations = views.Where(view => _dateInAttributeRegex.IsMatch(view.Text)).Select(view => view.Path).ToList();

        // Assert
        Assert.NotEmpty(views);
        Assert.True(
            violations.Count == 0,
            $"The date shapes of Orchard Core render a <time> element, which breaks an attribute. Convert the date with ILocalClock and format it in: {string.Join(", ", violations)}.");
    }

    // The expression is slow on a large file, so it only reads the ones that name the interface.
    private static IEnumerable<string> FindBackgroundTasks(string text)
        => text.Contains("IBackgroundTask", StringComparison.Ordinal)
            ? _backgroundTaskRegex.Matches(text).Select(match => match.Groups["name"].Value)
            : [];

    // The startups that register a job, with AddJob or with a helper of a Core project that does.
    private static HashSet<(string Module, string Startup)> FindRegistrations()
    {
        var helpers = SourceFiles("src/Core", "*.cs")
            .SelectMany(file => _helperRegex.Matches(file.Text))
            .Select(match => (Name: match.Groups["name"].Value, Body: match.Value))
            .ToList();
        var calls = new HashSet<string>(StringComparer.Ordinal) { "AddJob" };

        while (helpers.Any(helper => calls.Any(call => CallOf(call).IsMatch(helper.Body)) && calls.Add(helper.Name)))
        {
        }

        var call = new Regex($@"^(?!\s*//).*\.(?:{string.Join('|', calls)})\s*[<(]", RegexOptions.Multiline);
        var registrations = new HashSet<(string Module, string Startup)>();

        foreach (var file in SourceFiles("src/Modules", "*.cs"))
        {
            foreach (Match match in call.Matches(file.Text))
            {
                var name = _classRegex.Matches(file.Text).Last(type => type.Index < match.Index).Groups["name"].Value;
                var startup = $"{_namespaceRegex.Match(file.Text).Groups["name"].Value}.{name}";

                registrations.Add((file.Path.Split('/')[2], startup));
            }
        }

        return registrations;
    }

    private static Regex CallOf(string method)
        => new($@"(?:services|\))?\s*\.{method}\s*[<(]");

    private static IEnumerable<(string Path, string Text)> SourceFiles(string folder, string searchPattern)
    {
        var root = FindRepositoryRoot();

        return SourceTreeFiles.Enumerate(Path.Combine(root, folder), searchPattern, SkipsDirectory)
            .Select(path => (Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/'), File.ReadAllText(path).ReplaceLineEndings("\n")));
    }

    private static bool SkipsDirectory(string directory)
        => SourceTreeFiles.IsBuildOutputDirectory(directory) || Path.GetFileName(directory) is "node_modules" or "wwwroot" or "CrestApps.Docs" or "App_Data";

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "tests", "CrestApps.OrchardCore.Tests")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }
}
