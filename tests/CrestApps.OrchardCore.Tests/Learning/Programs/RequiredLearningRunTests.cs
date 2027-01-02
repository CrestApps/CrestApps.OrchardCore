using CrestApps.OrchardCore.Learning.Programs;
using CrestApps.OrchardCore.Learning.Programs.Models;
using CrestApps.OrchardCore.Learning.Programs.Core.Services;
using CrestApps.OrchardCore.Learning.Programs.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Learning.Programs;

/// <summary>
/// A preview of a rule says what the run then does, changes nothing itself, and a rule that can't run says why.
/// </summary>
public sealed class RequiredLearningRunTests
{
    [Fact]
    public async Task PreviewRunAsync_SaysWhatTheRunDoes_AndChangesNothing()
    {
        // Arrange: Ana completed the course and Ben is on it before anyone requires it.
        var h = await ProgramsHarness.CreateAsync();

        h.Audiences["field"] = ["ana", "ben", "cid"];
        await h.CompleteCourseAsync("ana", "c1");
        await h.Inner.EnrollAsync("ben", "c1");

        var id = await SaveAsync(h, Rule());

        // Act
        var preview = await PreviewAsync(h, id);
        var untouched = await PeopleAsync(h, id);
        var notYetEnrolled = await h.EnrollmentsAsync("cid", "c1");
        var run = await RunAsync(h, id);
        var people = await PeopleAsync(h, id);
        var again = await PreviewAsync(h, id);

        // Assert
        Assert.Null(preview.Problem);
        Assert.Equal(3, preview.Covered);
        Assert.Equal(
            [("ana", RequiredLearningRunStanding.Completed), ("ben", RequiredLearningRunStanding.Assigned), ("cid", RequiredLearningRunStanding.ToStart)],
            preview.Required.Select(person => (person.UserId, person.Standing)).Order());
        Assert.Empty(preview.Released);
        Assert.Empty(preview.ToStart);
        Assert.Empty(untouched);
        Assert.Empty(notYetEnrolled);

        Assert.Equal((preview.Covered, preview.Required.Count, preview.Released.Count), (run.Covered, run.Added, run.Removed));
        Assert.Equal(
            preview.Required.Select(person => (person.UserId, person.DueUtc)).Order(),
            people.Values.Select(person => (person.UserId, person.DueUtc)).Order());
        Assert.Equal(RequiredLearningState.Completed, people["ana"].State);
        Assert.Single(await h.EnrollmentsAsync("cid", "c1"));
        Assert.Equal(["ben", "cid"], h.Observer.Events.Where(text => text.StartsWith("required:", StringComparison.Ordinal)).Select(text => text.Split(':')[1]).Order());

        // Nothing is left for a second run.
        Assert.Equal((3, 0, 0, 0), (again.Covered, again.Required.Count, again.Released.Count, again.ToStart.Count));
    }

    [Fact]
    public async Task PreviewRunAsync_ShowsWhoJoinedAndWhoLeft()
    {
        // Arrange
        var h = await ProgramsHarness.CreateAsync();

        h.Audiences["field"] = ["ana", "ben"];

        var id = await SaveAsync(h, Rule());

        await RunAsync(h, id);
        h.Audiences["field"] = ["ben", "dee"];

        // Act
        var preview = await PreviewAsync(h, id);
        var run = await RunAsync(h, id);
        var people = await PeopleAsync(h, id);

        // Assert
        Assert.Equal(["dee"], preview.Required.Select(person => person.UserId));
        Assert.Equal(["ana"], preview.Released);
        Assert.Equal((2, 1, 1), (run.Covered, run.Added, run.Removed));
        Assert.Equal(RequiredLearningState.NotRequired, people["ana"].State);
    }

    [Theory]
    [InlineData("gone", "no longer exists")]
    [InlineData("off", "turned off")]
    [InlineData("audience", "'field' can't be found")]
    public async Task ARuleThatCannotRun_SaysWhy_AndReleasesNobody(string what, string expected)
    {
        // Arrange
        var h = await ProgramsHarness.CreateAsync();

        h.Audiences["field"] = ["ana"];

        var id = await SaveAsync(h, Rule());

        await RunAsync(h, id);

        if (what == "audience")
        {
            h.Audiences.Clear();
        }
        else if (what == "off")
        {
            await h.RunAsync(async services =>
            {
                var service = services.GetRequiredService<IRequiredLearningService>();
                var rule = await service.FindByIdAsync(id);

                rule.Enabled = false;

                return await service.SaveAsync(rule);
            });
        }

        var asked = what == "gone" ? "no-such-rule" : id;

        // Act
        var preview = await PreviewAsync(h, asked);
        var run = await RunAsync(h, asked);
        var people = await PeopleAsync(h, id);

        // Assert
        Assert.Contains(expected, preview.Problem, StringComparison.Ordinal);
        Assert.Equal(preview.Problem, run.Problem);
        Assert.Equal((0, 0, 0, 0), (run.Covered, run.Added, run.Removed, run.Changed));
        Assert.Equal(RequiredLearningState.Required, people["ana"].State);
    }

    [Fact]
    public async Task WhoHasToDoItAgain_AfterTheRulesDate_GetsTimeForIt()
    {
        // Arrange: Ana left the group, the rule's date passed, and she is back.
        var h = await ProgramsHarness.CreateAsync();
        var rule = Rule();

        rule.DueRule = RequiredLearningDueRule.FixedDate;
        rule.DueDate = DateOnly.FromDateTime(h.Clock.UtcNow).AddDays(5);
        h.Audiences["field"] = ["ana", "ben"];

        var id = await SaveAsync(h, rule);

        await RunAsync(h, id);
        h.Audiences["field"] = ["ben"];
        await RunAsync(h, id);
        h.Audiences["field"] = ["ana", "ben"];
        h.Clock.UtcNow = h.Clock.UtcNow.AddDays(20);

        // Act
        var preview = await PreviewAsync(h, id);

        await RunAsync(h, id);

        var people = await PeopleAsync(h, id);

        // Assert
        var expected = h.Clock.UtcNow.Date.AddDays(rule.DueDays + 1).AddSeconds(-1);

        Assert.Equal([("ana", expected)], preview.Required.Select(person => (person.UserId, person.DueUtc.Value)));
        Assert.Equal(expected, people["ana"].DueUtc);
        Assert.Equal(RequiredLearningState.Required, people["ana"].State);
    }

    [Fact]
    public async Task WhoAnEarlierRunDidNotTell_IsShown_AndToldOnce()
    {
        // Arrange: a run enrolled Ana and stopped before it told her.
        var h = await ProgramsHarness.CreateAsync();

        h.Audiences["field"] = ["ana"];

        var id = await SaveAsync(h, Rule());

        await RunAsync(h, id);
        await h.RunAsync(async services =>
        {
            var store = services.GetRequiredService<RequiredLearningAssignmentStore>();
            var assignment = (await store.ListByRequirementAsync(id)).Single();

            assignment.RequiredNotifiedUtc = null;
            await store.UpdateAsync(assignment);
        });
        h.Observer.Events.Clear();

        // Act
        var preview = await PreviewAsync(h, id);

        await RunAsync(h, id);

        var again = await PreviewAsync(h, id);

        // Assert
        Assert.Equal(["ana"], preview.ToTell.Select(person => person.UserId));
        Assert.Empty(preview.ToStart);
        Assert.Equal(["required:ana"], h.Observer.Events);
        Assert.Empty(again.ToTell);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AChangedRule_IsAppliedAtTheNextPass(bool isChanged)
    {
        // Arrange
        var h = await ProgramsHarness.CreateAsync();

        h.Audiences["field"] = ["ana"];

        var id = await SaveAsync(h, Rule());

        await RunAsync(h, id);
        h.Audiences["field"] = ["ana", "ben"];
        h.Clock.UtcNow = h.Clock.UtcNow.AddHours(1);

        if (isChanged)
        {
            await h.RunAsync(async services =>
            {
                var service = services.GetRequiredService<IRequiredLearningService>();

                return await service.SaveAsync(await service.FindByIdAsync(id));
            });
        }

        // Act
        await h.RunAsync(services => new RequiredLearningBackgroundTask().DoWorkAsync(services, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(isChanged, (await PeopleAsync(h, id)).ContainsKey("ben"));
    }

    private static LearningRequirement Rule() => new()
    {
        Name = "Safety basics",
        TargetKind = ProgramsConstants.TargetKinds.Course,
        TargetId = "c1",
        AudienceName = "field",
        DueRule = RequiredLearningDueRule.DaysAfterRequired,
        DueDays = 10,
    };

    private static async Task<string> SaveAsync(ProgramsHarness h, LearningRequirement rule)
    {
        Assert.Empty(await h.RunAsync(services => services.GetRequiredService<IRequiredLearningService>().SaveAsync(rule)));

        return rule.ItemId;
    }

    private static Task<RequiredLearningRunPreview> PreviewAsync(ProgramsHarness h, string id)
        => h.RunAsync(services => services.GetRequiredService<IRequiredLearningService>().PreviewRunAsync(id));

    private static Task<RequiredLearningRunResult> RunAsync(ProgramsHarness h, string id)
        => h.RunAsync(services => services.GetRequiredService<IRequiredLearningService>().RunAsync(id, "admin"));

    private static Task<Dictionary<string, RequiredLearningAssignment>> PeopleAsync(ProgramsHarness h, string id)
        => h.RunAsync(async services => (await services.GetRequiredService<IRequiredLearningService>().PageAsync(id, null, 0, 50)).Items.ToDictionary(item => item.UserId, StringComparer.Ordinal));
}
