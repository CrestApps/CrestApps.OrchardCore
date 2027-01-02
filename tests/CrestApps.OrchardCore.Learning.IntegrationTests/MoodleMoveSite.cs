using System.Globalization;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Core.Indexes;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle;
using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.SitePackages;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Learning.Moodle;
using CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;
using CrestApps.OrchardCore.Tests.Learning.Moodle.SitePackages;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Lists.Models;
using OrchardCore.Users;
using YesSql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// A site of its own with everything a move from Moodle can use, to move whole lab sites to.
/// </summary>
internal sealed class MoodleMoveSite : IAsyncDisposable
{
    private static readonly string[] _features =
    [
        MoodleConstants.MoveFeature,
        LearningConstants.Features.CourseCategories,
        LearningConstants.Features.Cohorts,
        LearningConstants.Features.LearnerPages,
        "CrestApps.OrchardCore.Learning.Assessments",
        "CrestApps.OrchardCore.Learning.Assessments.Gradebook",
        CrestApps.OrchardCore.Learning.Coursework.CourseworkConstants.Feature,
        CrestApps.OrchardCore.Learning.Surveys.LearningSurveysConstants.Feature,
        CrestApps.OrchardCore.Learning.Packages.PackagesConstants.Features.Scorm,
        CrestApps.OrchardCore.Users.UsersConstants.Feature.Cohorts,
    ];

    private readonly OrchardTestHost _host;

    private MoodleMoveSite(OrchardTestHost host)
    {
        _host = host;
    }

    public string AdminId { get; private set; }

    public static async Task<MoodleMoveSite> StartAsync(string name, string[] mediaExtensions = null, params string[] features)
    {
        var options = new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(MoodleMoveSite).Assembly,
            Name = name,
        };

        // The tests of this process run at the same time, each on a site of its own.
        options.Configuration[$"OrchardCore:{MoodleConstants.MoveConfigurationSection}:{nameof(MoodleMoveOptions.RunsPerServer)}"] = "100";

        foreach (var (index, extension) in (mediaExtensions ?? []).Index())
        {
            options.Configuration[$"OrchardCore:OrchardCore_Media:AllowedFileExtensions:{index}"] = extension;
        }

        var host = await OrchardTestHost.StartAsync(options);
        await host.SetupTenantAsync(ShellSettings.DefaultShellName, "Blank", [.. _features, .. features]);

        var site = new MoodleMoveSite(host);
        site.AdminId = await site.RunAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();

            return await users.GetUserIdAsync(await users.FindByNameAsync("admin"));
        });

        return site;
    }

    /// <summary>
    /// Creates an HTTP client that is signed in as the administrator.
    /// </summary>
    public Task<HttpClient> CreateAdminClientAsync()
        => _host.CreateClientAsync(userName: "admin", cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>
    /// Creates an HTTP client of a visitor.
    /// </summary>
    public Task<HttpClient> CreateClientAsync()
        => _host.CreateClientAsync(cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>
    /// Gives the site a plan, as its operator does for a site that was bought.
    /// </summary>
    public Task LimitAsync(params (string Kind, int Limit)[] limits)
        => _host.ConfigureTenantAsync(
            ShellSettings.DefaultShellName,
            [(TenantHierarchyConstants.SettingsKeys.Role, TenantHierarchyConstants.Roles.Child), .. limits.Select(limit => ($"{TenantHierarchyConstants.SettingsKeys.Plan}:Limits:{limit.Kind}", limit.Limit.ToString(CultureInfo.InvariantCulture)))]);

    /// <summary>
    /// Gets where the site answers.
    /// </summary>
    public Uri BaseAddress => _host.BaseAddress;

    public ValueTask DisposeAsync()
        => _host.DisposeAsync();

    public async Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> work)
    {
        T result = default;
        await _host.InTenantAsync(ShellSettings.DefaultShellName, async services => result = await work(services));

        return result;
    }

    /// <summary>
    /// Makes a source with courses of the lab.
    /// </summary>
    public Task<MoodleSource> AddSourceAsync(string version, params string[] courses)
        => AddSourceAsync([.. courses.Select(course => (course, (Stream)File.OpenRead(MoodleLabBackups.PathOf(version, course))))]);

    /// <summary>
    /// Makes a source with backups.
    /// </summary>
    public async Task<MoodleSource> AddSourceAsync(params (string Name, Stream Backup)[] backups)
    {
        var source = await RunAsync(services => services.GetRequiredService<IMoodleSourceService>().CreateAsync(null, AdminId, TestContext.Current.CancellationToken));

        foreach (var (course, backup) in backups)
        {
            var added = await RunAsync(async services =>
            {
                await using var stream = backup;

                return await services.GetRequiredService<IMoodleSourceService>().AddFileAsync(source.ItemId, course + ".mbz", stream, TestContext.Current.CancellationToken);
            });

            Assert.True(added.Succeeded, added.Error);
        }

        return await RunAsync(services => services.GetRequiredService<IMoodleSourceStore>().FindByIdAsync(source.ItemId, TestContext.Current.CancellationToken).AsTask());
    }

    /// <summary>
    /// Makes a source with the package of a whole site of the lab, as a browser uploads it. With a source, it is a later package of the
    /// same move.
    /// </summary>
    public Task<MoodleSource> AddPackageAsync(string version, MoodleSource source = null)
        => AddPackageFromAsync(MoodleLabSitePackages.FolderOf(version), source);

    /// <summary>
    /// Makes a source with the package in a folder.
    /// </summary>
    public async Task<MoodleSource> AddPackageFromAsync(string folder, MoodleSource source = null)
    {
        var added = await RunAsync(async services =>
        {
            await using var manifest = File.OpenRead(Directory.GetFiles(folder, "*" + SitePackageFormat.ManifestExtension).Single());

            return await services.GetRequiredService<IMoodlePackageService>().AddAsync(source?.ItemId, manifest, AdminId, TestContext.Current.CancellationToken);
        });

        Assert.True(added.Succeeded, added.Error);

        foreach (var volume in added.Package.Volumes)
        {
            added = await RunAsync(async services =>
            {
                await using var content = File.OpenRead(Path.Combine(folder, volume.Name));

                return await services.GetRequiredService<IMoodlePackageService>().AddVolumeAsync(added.Source.ItemId, added.Package.Id, volume.Name, content, TestContext.Current.CancellationToken);
            });

            Assert.True(added.Succeeded, added.Error);
        }

        return await RunAsync(services => services.GetRequiredService<IMoodleSourceStore>().FindByIdAsync(added.Source.ItemId, TestContext.Current.CancellationToken).AsTask());
    }

    /// <summary>
    /// Saves answers over the suggested ones.
    /// </summary>
    public Task AnswerAsync(MoodleSource source, IReadOnlyDictionary<string, string> answers)
        => RunAsync(services => services.GetRequiredService<IMoodleMappingService>().SaveAsync(source.SiteKey, answers, AdminId, TestContext.Current.CancellationToken));

    /// <summary>
    /// Gets the questions without an answer.
    /// </summary>
    public Task<List<string>> GetUnansweredAsync(MoodleSource source)
        => RunAsync(async services =>
        {
            await using var records = (await services.GetRequiredService<MoodleSourceWorkspaces>().OpenAsync(source, TestContext.Current.CancellationToken)).Source;
            var resolved = await services.GetRequiredService<IMoodleMappingService>().ResolveAsync(records, TestContext.Current.CancellationToken);

            return resolved.Unanswered.Select(question => question.Key).ToList();
        });

    /// <summary>
    /// Answers every question so that a move brings as much as it can.
    /// </summary>
    public static string Answer(string key)
        => key.StartsWith("activity:", StringComparison.Ordinal) ? "draft" : "merge";

    /// <summary>
    /// Runs a move to its end and gives its outcomes, as "kind id: outcome reason".
    /// </summary>
    public async Task<IReadOnlyList<ImportLedgerEntry>> MoveAsync(MoodleSource source, bool isDryRun = false, Func<string, string> answerWith = null)
    {
        if (answerWith is not null)
        {
            await AnswerAsync(source, (await GetUnansweredAsync(source)).ToDictionary(key => key, answerWith));
        }

        return await WorkAsync(await RunAsync(services => services.GetRequiredService<IMoodleRunService>().StartAsync(source.ItemId, isDryRun, AdminId, TestContext.Current.CancellationToken)));
    }

    /// <summary>
    /// Compares the site with the backups, and returns what was found.
    /// </summary>
    public async Task<IReadOnlyList<ImportLedgerEntry>> CompareAsync(MoodleSource source)
        => await WorkAsync(await RunAsync(services => services.GetRequiredService<IMoodleRunService>().StartComparisonAsync(source.ItemId, AdminId, TestContext.Current.CancellationToken)));

    // Lets the background task work until the run has ended.
    private async Task<IReadOnlyList<ImportLedgerEntry>> WorkAsync(MoodleRunResult started)
    {
        Assert.True(started.Succeeded, $"{started.Error} {started.ErrorDetail}");

        var run = started.Run;

        for (var turn = 0; turn < 20 && run.Status is ImportRunStatus.Waiting or ImportRunStatus.Running; turn++)
        {
            await RunAsync(services => services.GetRequiredService<LeasedWorkRunner<MoodleRun>>().RunDueAsync(TestContext.Current.CancellationToken));
            run = await RunAsync(async services => await services.GetRequiredService<IImportRunStore>().FindByIdAsync(run.ItemId, TestContext.Current.CancellationToken));
        }

        Assert.Equal((ImportRunStatus.Completed, null), (run.Status, run.StatusReason?.Code));

        return await RunAsync(async services => (await services.GetRequiredService<IImportLedger>()
            .PageAsync(new ImportLedgerQuery { RunId = run.ItemId }, 0, 5000, TestContext.Current.CancellationToken)).Items);
    }

    /// <summary>
    /// Adds courses as a run leaves them: drafts the ledger knows, each with one link that is the activity "{id}1".
    /// </summary>
    public Task<Dictionary<string, string>> AddCoursesAsync(StubRecordSource source, params string[] ids)
        => RunAsync(async services =>
        {
            var contents = services.GetRequiredService<IContentManager>();
            var courses = new Dictionary<string, string>(StringComparer.Ordinal);
            var results = new List<ImportLedgerResult>();

            foreach (var id in ids)
            {
                var course = await contents.NewAsync(LearningConstants.ContentTypes.Course);
                var item = await contents.NewAsync(LearningConstants.ContentTypes.LinkLesson);
                item.DisplayText = "Link " + id;
                item.Alter<ContainedPart>(part =>
                {
                    part.ListContentItemId = course.ContentItemId;
                    part.ListContentType = course.ContentType;
                });
                item.Alter<CourseItemPart>(part => part.Gradable = true);
                await contents.CreateAsync(item, VersionOptions.Draft);

                course.DisplayText = "Course " + id;
                course.Alter<CourseOutlinePart>(part => part.Sections = [new CourseSection { Id = "s", Title = "Section", Items = [new CourseOutlineItem { ContentItemId = item.ContentItemId }] }]);
                await contents.CreateAsync(course, VersionOptions.Draft);

                courses[id] = course.ContentItemId;
                results.Add(ToResult(source, MoodleTables.Courses, id, course.ContentItemId));
                results.Add(ToResult(source, MoodleTables.CourseModules, id + "1", item.ContentItemId));
            }

            await services.GetRequiredService<IImportLedger>().RecordAsync(new ImportRun { ItemId = "courses", SourceSystem = source.SiteKey }, results);
            await services.GetRequiredService<ISession>().SaveChangesAsync();

            return courses;
        });

    private static ImportLedgerResult ToResult(StubRecordSource source, string kind, string id, string contentItemId)
        => new()
        {
            Key = new ExternalRecordKey(source.SiteKey, kind, id),
            Target = new RecordRef(RecordKinds.ContentItem, contentItemId),
            Outcome = ImportOutcome.Created,
        };

    /// <summary>
    /// Gives every enrollment of the site with its progress, as
    /// "course person: status completed percent grade | grants | item=state completed score".
    /// </summary>
    public Task<List<string>> DescribeLearnersAsync()
        => RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var users = services.GetRequiredService<UserManager<IUser>>();
            var contents = services.GetRequiredService<IContentManager>();
            var progress = (await session.Query<EnrollmentProgress, EnrollmentProgressIndex>(collection: LearningConstants.CollectionName).ListAsync()).ToDictionary(item => item.EnrollmentId);
            var lines = new List<string>();

            foreach (var enrollment in await session.Query<Enrollment, EnrollmentIndex>(collection: LearningConstants.CollectionName).ListAsync())
            {
                var items = new List<string>();

                foreach (var item in progress.GetValueOrDefault(enrollment.ItemId)?.Items ?? [])
                {
                    items.Add(FormattableString.Invariant($"{(await contents.GetAsync(item.ContentItemId, VersionOptions.Latest)).DisplayText}={item.State} {item.CompletedUtc:s} {item.Score}").TrimEnd());
                }

                var head = FormattableString.Invariant($"{(await contents.GetAsync(enrollment.CourseId, VersionOptions.Latest)).DisplayText}, {(await users.FindByIdAsync(enrollment.UserId)).UserName}: {enrollment.Status} {enrollment.CompletedUtc:s} {enrollment.ProgressPercent}% {enrollment.Grade}");
                lines.Add($"{head} | {string.Join(", ", enrollment.Grants.Select(grant => FormattableString.Invariant($"{grant.Source} {grant.GrantedUtc:s} {grant.AccessEndsUtc:s}").TrimEnd()))} | {string.Join(", ", items.Order(StringComparer.Ordinal))}");
            }

            return lines.Order(StringComparer.Ordinal).ToList();
        });

    public static IEnumerable<string> Describe(IEnumerable<ImportLedgerEntry> entries, params string[] kinds)
        => entries
            .Where(entry => kinds.Length == 0 || kinds.Contains(entry.SourceKind))
            .OrderBy(entry => entry.SourceKind, StringComparer.Ordinal)
            .ThenBy(entry => entry.SourceId.Length)
            .ThenBy(entry => entry.SourceId, StringComparer.Ordinal)
            .Select(entry => $"{entry.SourceKind} {entry.SourceId}: {entry.Outcome} {entry.Reason?.Code} {string.Join('|', entry.Reason?.Values ?? [])}".TrimEnd());
}
