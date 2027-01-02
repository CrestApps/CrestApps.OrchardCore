using System.Net;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Plans;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.SiteLimits;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Admin;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// A move to a site that was bought, whose plan has limits.
/// </summary>
public sealed class MoodlePlanTests
{
    private const string Manager = "Training manager";

    [Fact]
    public async Task APlanWithoutRoom_IsToldByTheDryRun_AndKeptByTheRun()
    {
        // Arrange: a plan for one published course and the one administrator, and nobody who learns.
        await using var site = await MoodleMoveSite.StartAsync("moodle-plan", [".txt"], SiteLimitsConstants.Feature);
        await AddManagerRoleAsync(site);
        await site.LimitAsync((LearningLimitKinds.PublishedCourses, 1), (SiteLimitKinds.Staff, 1), (LearningLimitKinds.Learners, 0));
        var source = await site.AddPackageAsync("5.3");

        var answers = (await site.GetUnansweredAsync(source)).ToDictionary(key => key, MoodleMoveSite.Answer);
        answers["role:10:manager"] = "role:" + Manager;
        await site.AnswerAsync(source, answers);

        // Act
        var dry = await site.MoveAsync(source, isDryRun: true);
        var rooms = await CompareAsync(site, dry[0].RunId);
        var report = await ReadAsync(site, $"Admin/learning/moodle/runs/{dry[0].RunId}/report");
        var move = await ReadAsync(site, $"Admin/learning/moodle/{source.ItemId}");
        await site.LimitAsync((LearningLimitKinds.PublishedCourses, 3), (SiteLimitKinds.Staff, 2), (LearningLimitKinds.Learners, 100));
        var larger = await CompareAsync(site, dry[0].RunId);
        await site.LimitAsync((LearningLimitKinds.PublishedCourses, 1), (SiteLimitKinds.Staff, 1), (LearningLimitKinds.Learners, 0));
        var run = await site.MoveAsync(source);
        var published = await site.RunAsync(services => services.GetRequiredService<CourseLookup>().CountPublishedAsync(TestContext.Current.CancellationToken));

        // Assert: what the dry run tells is what the run finds.
        Assert.Equal(
            ["Learners in a month: 1 of 0", "Published courses: 3 of 1", "Staff accounts: 2 of 1"],
            rooms.Select(room => $"{room.Title}: {room.Needed} of {room.Limit}"));
        Assert.All(rooms, room => Assert.False(room.Fits));
        Assert.Contains("2 courses stay drafts after the run.", report, StringComparison.Ordinal);
        Assert.Contains("1 person moves without the role that opens the admin.", report, StringComparison.Ordinal);
        Assert.Contains("The last dry run found more than the plan of this site allows.", move, StringComparison.Ordinal);
        Assert.Equal(3, larger.Count);
        Assert.All(larger, room => Assert.True(room.Fits));
        Assert.Equal(1, published);
        Assert.Equal(2, run.Count(entry => entry is { SourceKind: MoodleLedgerKinds.PublishedCourses, Outcome: ImportOutcome.NotCarried, Reason.Code: MoodleReasons.PublishRefused }));
        Assert.Equal(
            ["UserRefused"],
            run.Where(entry => entry.Outcome == ImportOutcome.Failed).Select(entry => entry.Reason.Code));

        // The people who learn are never left behind, whatever the plan says.
        Assert.DoesNotContain(run, entry => entry.SourceKind == MoodleTables.Enrolments && entry.Outcome == ImportOutcome.Failed);
        Assert.Equal(
            dry.Count(entry => entry.SourceKind == MoodleTables.Enrolments && entry.Outcome == ImportOutcome.Created),
            run.Count(entry => entry.SourceKind == MoodleTables.Enrolments && entry.Outcome == ImportOutcome.Created));
    }

    private static Task<IReadOnlyList<MoodlePlanRoom>> CompareAsync(MoodleMoveSite site, string runId)
        => site.RunAsync(async services => await services.GetRequiredService<IMoodlePlanCheck>().CompareAsync(
            await services.GetRequiredService<IMoodleRunStore>().FindAsync(runId, TestContext.Current.CancellationToken),
            TestContext.Current.CancellationToken));

    private static async Task<string> ReadAsync(MoodleMoveSite site, string path)
    {
        using var client = await site.CreateAdminClientAsync();
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private static Task<bool> AddManagerRoleAsync(MoodleMoveSite site)
        => site.RunAsync(async services => (await services.GetRequiredService<RoleManager<IRole>>().CreateAsync(new Role
        {
            RoleName = Manager,
            RoleClaims = [new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = AdminPermissions.AccessAdminPanel.Name }],
        })).Succeeded);
}
