using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Moodle;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Cohorts;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Tests.Learning.Moodle;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Users.Core.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Media;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using YesSql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The comparison of a site with the Moodle it came from.
/// </summary>
public sealed class MoodleComparisonTests
{
    private const string TextFile = "checklist.txt";

    [Theory]
    [InlineData("4.1")]
    [InlineData("4.5")]
    [InlineData("5.3")]
    public async Task ASiteNobodyChanged_IsTheSameAsMoodle(string version)
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-comparison");
        var source = await site.AddSourceAsync(version, MoodleLabBackups.CoursesOf(version));
        await MoveAsync(site, source);

        // Act
        var found = await site.CompareAsync(source);

        // Assert
        // The media library takes no text files as the site stands, so the run said so and the comparison says it again.
        Assert.Equal(["course_modules A file: Missing", $"files {TextFile}: Missing"], DescribeOpen(found));
        Assert.All(
            new[] { MoodleTables.Users, MoodleTables.GroupMembers, MoodleTables.Courses, MoodleTables.CourseModules, MoodleTables.Files, MoodleTables.Enrolments, MoodleTables.CourseModuleCompletions, MoodleTables.CourseCompletions, MoodleTables.Grades, MoodleTables.QuizAttempts, MoodleTables.QuizGrades, MoodleTables.FeedbackCompletions, MoodleTables.ChoiceAnswers },
            kind => Assert.Contains(found, entry => entry.SourceKind == kind && entry.Outcome == ImportOutcome.Unchanged));
    }

    [Fact]
    public async Task EveryPlantedDifference_IsFound_AndNothingElse()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-differences", [".txt"]);
        var source = await site.AddSourceAsync("5.3", "FORK-1", "FIRE", "ALL");
        Assert.Equal(MoodleRunErrors.NothingMoved, (await StartAsync(site, source)).Error);
        await MoveAsync(site, source);
        var clean = await site.CompareAsync(source);
        Assert.Empty(DescribeOpen(clean));
        var planted = await PlantAsync(site, clean);

        // Act
        var found = await site.CompareAsync(source);

        // Assert
        Assert.Equal(11, planted.Count);
        Assert.Equal(planted.Order(StringComparer.Ordinal), found.Where(entry => entry.Outcome is ImportOutcome.Conflict or ImportOutcome.Failed).Select(KeyOf).Order(StringComparer.Ordinal));
        await AssertAcceptingAsync(site, source, found);
    }

    [Fact]
    public async Task APersonWhoIsForgotten_IsNamedNowhere_AndTheNumbersStay()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-forgotten", [".txt"]);
        var source = await site.AddSourceAsync("5.3", "FORK-1");
        await MoveAsync(site, source);
        var person = (await site.CompareAsync(source)).First(entry => entry.SourceKind == MoodleTables.Users && IsOwn(entry) && entry.Label.StartsWith("Bruno", StringComparison.Ordinal));
        await ChangeUserAsync(site, person, user => user.Email = "other@example.com");
        var runId = (await site.CompareAsync(source))[0].RunId;
        Assert.Equal(1, await ChangeAsync(site, runId, (service, run) => service.AcceptAsync(run, null, new ImportLedgerQuery(), "Bruno asked for it", site.AdminId)));
        var before = await GetTotalsAsync(site, runId);

        // Act
        var result = await site.RunAsync(async services =>
        {
            var done = new PersonalDataAnonymizeResult();
            var contributor = services.GetServices<IPersonalDataContributor>().Single(contributor => contributor.GetType().Name == "MoodlePersonalDataContributor");
            await contributor.AnonymizeAsync(new PersonalDataAnonymizeContext(new PersonalDataSubject(person.Target.Id), "Erased", done), TestContext.Current.CancellationToken);

            return done;
        });

        // Assert
        var entries = await site.RunAsync(async services => (await services.GetRequiredService<ISession>().Query<ImportLedgerEntry>(collection: ImportLedgerConstants.CollectionName).ListAsync(TestContext.Current.CancellationToken)).ToList());
        Assert.DoesNotContain(entries, entry => entry.Label?.Contains("Bruno", StringComparison.OrdinalIgnoreCase) == true || entry.Reason?.Values?.Any(value => value.Contains("bruno", StringComparison.OrdinalIgnoreCase) || value.Contains("other@", StringComparison.Ordinal)) == true);
        Assert.Contains(entries, entry => entry.Label?.StartsWith("Ada", StringComparison.Ordinal) == true);
        Assert.Equal(before, await GetTotalsAsync(site, runId));
        Assert.Empty(await site.RunAsync(async services => (await services.GetRequiredService<ISession>().Query<MoodleAcceptance>(collection: MoodleConstants.MoveCollectionName).ListAsync(TestContext.Current.CancellationToken)).ToList()));
        Assert.Equal(["MoodleMoveAcceptedDifference", "MoodleMoveRecord"], result.Records.Keys.Order(StringComparer.Ordinal));
        Assert.Single(result.Warnings);
    }

    private static async Task<IEnumerable<string>> GetTotalsAsync(MoodleMoveSite site, string runId)
        => (await site.RunAsync(services => services.GetRequiredService<IImportLedger>().GetTotalsAsync(runId, TestContext.Current.CancellationToken)))
            .Select(total => $"{total.SourceKind} {total.Outcome} {total.ReasonCode} {total.GroupId}: {total.Count}");

    // Differences are accepted with a reason, stay accepted while they are the same, and the comparison is signed.
    private static async Task AssertAcceptingAsync(MoodleMoveSite site, MoodleSource source, IReadOnlyList<ImportLedgerEntry> found)
    {
        var runId = found[0].RunId;
        var grade = found.First(entry => entry.Outcome == ImportOutcome.Conflict && entry.Reason.Values is [MoodleComparedFields.Grade, ..]);
        Assert.Equal(MoodleSignOffErrors.OpenDifferences, await SignAsync(site, runId));

        Assert.Equal(1, await ChangeAsync(site, runId, (service, run) => service.AcceptAsync(run, [grade.GetKey()], null, "Rounded by hand", site.AdminId)));
        Assert.Equal(10, await ChangeAsync(site, runId, (service, run) => service.AcceptAsync(run, null, new ImportLedgerQuery(), "Planted for the test", site.AdminId)));
        Assert.Equal(1, await ChangeAsync(site, runId, (service, run) => service.WithdrawAsync(run, [grade.GetKey()])));
        Assert.Equal(MoodleSignOffErrors.OpenDifferences, await SignAsync(site, runId));
        Assert.Equal(1, await ChangeAsync(site, runId, (service, run) => service.AcceptAsync(run, [grade.GetKey()], null, "Rounded by hand", site.AdminId)));

        // The next comparison knows them, until one of them changes once more.
        var second = await site.CompareAsync(source);
        Assert.Empty(DescribeOpen(second));
        await ChangeEnrollmentAsync(site, grade, enrollment => enrollment.Grade += 1);
        var third = await site.CompareAsync(source);
        Assert.Single(DescribeOpen(third));
        Assert.Equal([KeyOf(grade)], third.Where(entry => entry.Reason?.Code == MoodleComparisonReasons.Different).Select(KeyOf));

        var thirdRun = third[0].RunId;
        Assert.Equal(1, await ChangeAsync(site, thirdRun, (service, run) => service.AcceptAsync(run, null, new ImportLedgerQuery { SourceKind = MoodleTables.Grades }, "Corrected here", site.AdminId)));
        Assert.Equal(MoodleSignOffErrors.Outdated, await SignAsync(site, runId));
        Assert.Null(await SignAsync(site, thirdRun));
        Assert.Equal(MoodleSignOffErrors.AlreadySigned, await SignAsync(site, thirdRun));
        Assert.Null(await ChangeAsync(site, thirdRun, (service, run) => service.WithdrawAsync(run, [grade.GetKey()])));

        Assert.Equal(4, (await site.RunAsync(services => services.GetRequiredService<IImportRunStore>().PageByImporterAsync(MoodleConstants.ComparisonImporter, 0, 10, TestContext.Current.CancellationToken))).Count);

        var signed = (await site.RunAsync(services => services.GetRequiredService<IMoodleReviewService>().FindAsync(source.SiteKey, TestContext.Current.CancellationToken))).FindSignOff(thirdRun);
        Assert.Equal(("Ada Admin", 3), (signed.Name, signed.Backups.Count));
        Assert.Equal(11, signed.Counts.Sum(counts => counts.Accepted));
        Assert.Equal(0, signed.Counts.Sum(counts => counts.Open));
        Assert.Contains(signed.Accepted, group => group is { Kind: MoodleTables.Grades, Explanation: "Corrected here", Count: 1 });
    }

    private static async Task<List<string>> PlantAsync(MoodleMoveSite site, IReadOnlyList<ImportLedgerEntry> clean)
    {
        var planted = new List<ImportLedgerEntry>();
        var used = new HashSet<string>(StringComparer.Ordinal);

        // Each in another record here, so one difference can't hide the next.
        ImportLedgerEntry Take(string kind, Func<ImportLedgerEntry, bool> which)
        {
            var entry = clean.First(entry => entry.SourceKind == kind && entry.Outcome == ImportOutcome.Unchanged && which(entry) && !used.Contains(entry.Target.Id));
            used.Add(entry.Target.Id);
            planted.Add(entry);

            return entry;
        }

        await ChangeEnrollmentAsync(site, Take(MoodleTables.Grades, entry => entry.Reason.Values is [MoodleComparedFields.Grade, ..]), enrollment => enrollment.Grade += 0.02m);
        await ChangeEnrollmentAsync(site, Take(MoodleTables.CourseCompletions, entry => entry.Reason.Values[1].Length > 0), enrollment => enrollment.CompletedUtc = enrollment.CompletedUtc.Value.AddDays(1));
        await ChangeEnrollmentAsync(site, Take(MoodleTables.Enrolments, entry => entry.Reason.Values is [MoodleComparedFields.Access, MoodleComparedValues.Yes, ..] && clean.Count(other => other.SourceKind == entry.SourceKind && other.Target == entry.Target) == 1), enrollment => enrollment.Status = EnrollmentStatus.Suspended);

        var score = Take(MoodleTables.Grades, entry => entry.Reason.Values is [MoodleComparedFields.Score, _, not ""]);
        await ChangeProgressAsync(site, score, items => items.First(item => item.Score == decimal.Parse(score.Reason.Values[2], System.Globalization.CultureInfo.InvariantCulture)).Score -= 5);
        await ChangeProgressAsync(site, Take(MoodleTables.CourseModuleCompletions, entry => entry.Reason.Values is [_, MoodleComparedValues.Completed, ..]), items =>
        {
            var item = items.First(item => item.State == CourseItemState.Completed);
            item.CompletedUtc = item.CompletedUtc.Value.AddDays(1);
        });

        await ChangeUserAsync(site, Take(MoodleTables.Users, IsOwn), user => user.Alter<UserFullNamePart>(part => part.LastName = "Somebody"));
        await ChangeUserAsync(site, Take(MoodleTables.Users, IsOwn), user => user.Email = "other@example.com");

        var member = Take(MoodleTables.GroupMembers, _ => true);
        await site.RunAsync(async services =>
        {
            var cohorts = services.GetRequiredService<ICohortService>();
            await cohorts.RemoveMembersAsync(member.GroupId, [member.Target.Id], site.AdminId, TestContext.Current.CancellationToken);

            return true;
        });

        var file = Take(MoodleTables.Files, entry => entry.Label == TextFile);
        var course = Take(MoodleTables.Courses, _ => true);
        var activity = Take(MoodleTables.CourseModules, entry => clean.All(other => other.SourceKind != MoodleTables.Files || other.Target.Id != entry.Target.Id));
        await site.RunAsync(async services =>
        {
            var contents = services.GetRequiredService<IContentManager>();
            var media = services.GetRequiredService<IMediaFileStore>();
            var item = await contents.GetAsync(file.Target.Id, VersionOptions.Latest);
            Assert.True(await media.TryDeleteFileAsync($"mediafields/{item.ContentType}/{item.ContentItemId}/{file.Label}"));
            await contents.RemoveAsync(await contents.GetAsync(activity.Target.Id, VersionOptions.Latest));

            var renamed = await contents.GetAsync(course.Target.Id, VersionOptions.Latest);
            renamed.DisplayText = "Renamed here";
            await services.GetRequiredService<ISession>().SaveAsync(renamed);

            return true;
        });

        return [.. planted.Select(KeyOf)];
    }

    private static bool IsOwn(ImportLedgerEntry entry)
        => entry.Reason.Values.Contains(MoodleComparedFields.LastName);

    private static string KeyOf(ImportLedgerEntry entry)
        => entry.SourceKind + " " + entry.SourceId;

    private static Task<bool> ChangeEnrollmentAsync(MoodleMoveSite site, ImportLedgerEntry entry, Action<Enrollment> change)
        => site.RunAsync(async services =>
        {
            var store = services.GetRequiredService<EnrollmentStore>();
            var enrollment = await store.FindByIdAsync(entry.Target.Id, TestContext.Current.CancellationToken);
            change(enrollment);
            await store.SaveAsync(enrollment, TestContext.Current.CancellationToken);

            return true;
        });

    private static Task<bool> ChangeProgressAsync(MoodleMoveSite site, ImportLedgerEntry entry, Action<IList<CourseItemProgress>> change)
        => site.RunAsync(async services =>
        {
            var store = services.GetRequiredService<EnrollmentProgressStore>();
            var progress = await store.FindByEnrollmentAsync(entry.Target.Id, TestContext.Current.CancellationToken);
            change(progress.Items);
            await store.SaveAsync(progress, TestContext.Current.CancellationToken);

            return true;
        });

    private static Task<bool> ChangeUserAsync(MoodleMoveSite site, ImportLedgerEntry entry, Action<User> change)
        => site.RunAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();
            var user = (User)await users.FindByIdAsync(entry.Target.Id);
            change(user);

            Assert.True((await users.UpdateAsync(user)).Succeeded);

            return true;
        });

    private static Task<MoodleRunResult> StartAsync(MoodleMoveSite site, MoodleSource source)
        => site.RunAsync(services => services.GetRequiredService<IMoodleRunService>().StartComparisonAsync(source.ItemId, site.AdminId, TestContext.Current.CancellationToken));

    private static Task<string> SignAsync(MoodleMoveSite site, string runId)
        => ChangeAsync(site, runId, (service, run) => service.SignOffAsync(run, " Ada Admin ", null, site.AdminId, TestContext.Current.CancellationToken));

    private static Task<T> ChangeAsync<T>(MoodleMoveSite site, string runId, Func<IMoodleComparisonService, ImportRun, Task<T>> change)
        => site.RunAsync(async services => await change(
            services.GetRequiredService<IMoodleComparisonService>(),
            await services.GetRequiredService<IImportRunStore>().FindByIdAsync(runId, TestContext.Current.CancellationToken)));

    private static IEnumerable<string> DescribeOpen(IEnumerable<ImportLedgerEntry> found)
        => found
            .Where(entry => entry.Outcome == ImportOutcome.Failed || (entry.Outcome == ImportOutcome.Conflict && entry.Reason.Code != MoodleComparisonReasons.Accepted))
            .Select(entry => $"{entry.SourceKind} {entry.Label}: {entry.Reason.Code} {string.Join('|', entry.Reason.Values ?? [])}".TrimEnd())
            .Order(StringComparer.Ordinal);

    private static async Task MoveAsync(MoodleMoveSite site, MoodleSource source)
    {
        // Backups of courses have no members of cohorts, so the groups of the courses become cohorts here.
        var answers = (await site.GetUnansweredAsync(source)).ToDictionary(key => key, key => key.StartsWith("activity:", StringComparison.Ordinal) ? "leave" : "merge");

        answers[MoodleCohortAnswers.Groups] = MoodleCohortAnswers.Cohort;
        await site.AnswerAsync(source, answers);
        await site.MoveAsync(source);
    }
}
