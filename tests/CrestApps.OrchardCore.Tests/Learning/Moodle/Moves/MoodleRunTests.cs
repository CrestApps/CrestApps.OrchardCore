using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// A run from Moodle: what a dry run tells, and that a run can be stopped anywhere without losing or doubling a record.
/// </summary>
public sealed class MoodleRunTests
{
    [Fact]
    public async Task ADryRun_TellsWhatTheRunDoes_AndWritesNothing()
    {
        // Arrange
        var people = People(script => script.WritesInPlan = true);
        var courses = Courses();
        await using var harness = await MoodleMoveHarness.CreateAsync([courses, people]);
        var source = await harness.AddSourceAsync("FIRE");

        // Act
        var dry = (await harness.StartAsync(source, isDryRun: true)).Run;
        await harness.WorkAsync();
        var foretold = await harness.OutcomesAsync(dry.ItemId);
        var writtenByDryRun = await harness.TargetsAsync();
        people.WritesInPlan = false;
        var real = (await harness.StartAsync(source)).Run;
        await harness.WorkAsync();

        // Assert
        Assert.Empty(writtenByDryRun);
        Assert.Equal(20, foretold.Count);
        Assert.Contains("user5:NotCarried:Fifth", foretold);
        Assert.Equal(foretold, await harness.OutcomesAsync(real.ItemId));
        Assert.Equal(16, (await harness.TargetsAsync()).Count);
        Assert.Equal(ImportRunStatus.Completed, (await harness.FindRunAsync(dry.ItemId)).Status);

        var ended = await harness.FindRunAsync(real.ItemId);
        Assert.Equal(ImportRunStatus.Completed, ended.Status);
        Assert.Equal(20, ended.Totals.Sum(total => total.Count));
        Assert.Equal("Fire safety", ended.Groups.Values.Single());
    }

    [Fact]
    public async Task ASecondRun_ChangesNothing()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync([People()]);
        var source = await harness.AddSourceAsync("FIRE");
        await harness.StartAsync(source);
        await harness.WorkAsync();

        // Act
        var second = (await harness.StartAsync(source)).Run;
        await harness.WorkAsync();

        // Assert
        Assert.Equal(8, (await harness.OutcomesAsync(second.ItemId)).Count(outcome => outcome.Contains(":Unchanged:", StringComparison.Ordinal)));
        Assert.Equal(8, (await harness.TargetsAsync()).Count);
    }

    /// <summary>
    /// The server is lost before each batch in turn, the first and last ones of both stages included.
    /// </summary>
    [Theory]
    [InlineData("user", 1)]
    [InlineData("user", 5)]
    [InlineData("user", 9)]
    [InlineData("course", 1)]
    [InlineData("course", 9)]
    public async Task AServerThatIsLost_IsReplaced_AndEachRecordIsCarriedOnce(string kind, int record)
    {
        // Arrange
        var people = People();
        var courses = Courses();
        var lost = false;
        (kind == "user" ? people : courses).Carrying = (_, first) =>
        {
            if (first == record && !lost)
            {
                lost = true;

                throw new OperationCanceledException();
            }

            return Task.CompletedTask;
        };
        await using var harness = await MoodleMoveHarness.CreateAsync([people, courses]);
        var run = (await harness.StartAsync(await harness.AddSourceAsync("FIRE"))).Run;

        // Act
        await harness.WorkAsync();
        var between = await harness.FindRunAsync(run.ItemId);
        harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(20);
        await harness.WorkAsync();

        // Assert
        Assert.True(lost);
        Assert.Equal(ImportRunStatus.Running, between.Status);
        Assert.Equal(ImportRunStatus.Completed, (await harness.FindRunAsync(run.ItemId)).Status);
        Assert.Equal(20, (await harness.OutcomesAsync(run.ItemId)).Count);
        Assert.Equal([1, 2, 3, 4, 6, 7, 8, 9], people.Carried.Order());
        Assert.Equal([1, 2, 3, 4, 6, 7, 8, 9], courses.Carried.Order());
        Assert.Equal(16, (await harness.TargetsAsync()).Distinct().Count());
    }

    [Fact]
    public async Task ARun_GivesWayAfterItsTurn_AndGoesOn()
    {
        // Arrange
        MoodleMoveHarness harness = null;
        var people = People(script => script.Carrying = (_, _) =>
        {
            harness.Clock.UtcNow = harness.Clock.UtcNow.AddMinutes(3);

            return Task.CompletedTask;
        });
        harness = await MoodleMoveHarness.CreateAsync([people]);
        await using var _ = harness;
        var run = (await harness.StartAsync(await harness.AddSourceAsync("FIRE"))).Run;

        // Act
        var (done, turns) = await harness.WorkAsync();

        // Assert: each batch takes longer than a turn, so the run comes back once for the second one and once to end.
        Assert.Equal((1, 2), (done, turns));
        Assert.Equal(ImportRunStatus.Completed, (await harness.FindRunAsync(run.ItemId)).Status);
        Assert.Equal(8, people.Carried.Count);
    }

    [Fact]
    public async Task OneBrokenRecord_CostsOnlyItself()
    {
        // Arrange
        var people = People(script => script.Broken.Add(3));
        await using var harness = await MoodleMoveHarness.CreateAsync([people]);

        // Act
        var run = (await harness.StartAsync(await harness.AddSourceAsync("FIRE"))).Run;
        await harness.WorkAsync();

        // Assert
        var outcomes = await harness.OutcomesAsync(run.ItemId);
        Assert.Equal(10, outcomes.Count);
        Assert.Single(outcomes, outcome => outcome == "user3:Failed:Error");
        Assert.Equal(7, (await harness.TargetsAsync()).Count);
        Assert.Equal(ImportRunStatus.Completed, (await harness.FindRunAsync(run.ItemId)).Status);
    }

    [Fact]
    public async Task ARunThatFailsTooOften_StopsItself_AndGoesOnWhenAPersonAcceptsIt()
    {
        // Arrange
        var people = People(script =>
        {
            script.Count = 40;
            script.Broken.UnionWith([1, 2, 3, 4, 6]);
        });
        await using var harness = await MoodleMoveHarness.CreateAsync([people], options: options => options.MinimumFailures = 5);
        var run = (await harness.StartAsync(await harness.AddSourceAsync("FIRE"))).Run;

        // Act
        await harness.WorkAsync();
        var stopped = await harness.FindRunAsync(run.ItemId);
        var carriedBefore = people.Carried.Count;
        var resumed = await harness.ChangeAsync(service => service.ResumeAsync(run.ItemId, TestContext.Current.CancellationToken));
        await harness.WorkAsync();

        // Assert
        Assert.Equal(ImportRunStatus.Stopped, stopped.Status);
        Assert.Equal(MoodleReasons.TooManyFailures, stopped.StatusReason.Code);
        Assert.Equal("5", stopped.StatusReason.Values[0]);
        Assert.Equal(0, carriedBefore);
        Assert.True(resumed.Succeeded);

        var ended = await harness.FindRunAsync(run.ItemId);
        Assert.Equal(ImportRunStatus.Completed, ended.Status);
        Assert.Null(ended.StatusReason);
        Assert.Equal(40, (await harness.OutcomesAsync(run.ItemId)).Count);
    }

    [Fact]
    public async Task ASecondRun_IsRefusedWhileOneIsOpen()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync([People()]);
        var source = await harness.AddSourceAsync("FIRE");

        // Act
        var first = await harness.StartAsync(source);
        var second = await harness.StartAsync(source, isDryRun: true);
        var removed = await harness.RunAsync(services => services.GetRequiredService<IMoodleSourceService>().DeleteAsync(source, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(first.Succeeded);
        Assert.Equal(MoodleRunErrors.AnotherRun, second.Error);
        Assert.Equal(MoodleSourceErrors.InUse, removed.Error);
    }

    [Fact]
    public async Task ARun_IsPausedAfterItsBatch_Resumed_AndCanceled()
    {
        // Arrange
        string runId = null;
        var people = People();
        people.Carrying = async (services, first) =>
        {
            if (first == 5)
            {
                await using var scope = services.GetRequiredService<IServiceScopeFactory>().CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<IMoodleRunService>().PauseAsync(runId, TestContext.Current.CancellationToken);
            }
        };
        await using var harness = await MoodleMoveHarness.CreateAsync([people]);
        runId = (await harness.StartAsync(await harness.AddSourceAsync("FIRE"))).Run.ItemId;

        // Act & Assert
        await harness.WorkAsync();
        Assert.Equal(ImportRunStatus.Paused, (await harness.FindRunAsync(runId)).Status);
        Assert.Equal(8, (await harness.FindWorkAsync(runId)).FindStage("user").Position);
        Assert.Equal((0, 0), await harness.WorkAsync());

        people.Carrying = null;
        Assert.True((await harness.ChangeAsync(service => service.ResumeAsync(runId, TestContext.Current.CancellationToken))).Succeeded);
        Assert.Equal(MoodleRunErrors.NotPossible, (await harness.ChangeAsync(service => service.ResumeAsync(runId, TestContext.Current.CancellationToken))).Error);
        await harness.WorkAsync();
        Assert.Equal(ImportRunStatus.Completed, (await harness.FindRunAsync(runId)).Status);
        Assert.Equal(8, people.Carried.Count);

        var next = (await harness.StartAsync((await harness.FindWorkAsync(runId)).SourceId)).Run.ItemId;
        Assert.True((await harness.ChangeAsync(service => service.CancelAsync(next, TestContext.Current.CancellationToken))).Succeeded);
        Assert.Equal(1, (await harness.WorkAsync()).Done);
        Assert.Equal(ImportRunStatus.Canceled, (await harness.FindRunAsync(next)).Status);
        Assert.Empty(await harness.OutcomesAsync(next));
    }

    [Fact]
    public async Task AStage_IsDoneAgain_ForTheRecordsThatFailed()
    {
        // Arrange
        var people = People(script => script.Broken.Add(3));
        var courses = Courses();
        await using var harness = await MoodleMoveHarness.CreateAsync([people, courses]);
        var run = (await harness.StartAsync(await harness.AddSourceAsync("FIRE"))).Run;
        await harness.WorkAsync();

        // Act
        people.Broken.Clear();
        var repeated = await harness.ChangeAsync(service => service.RepeatStageAsync(run.ItemId, "user", TestContext.Current.CancellationToken));
        await harness.WorkAsync();

        // Assert
        Assert.True(repeated.Succeeded);
        var outcomes = await harness.OutcomesAsync(run.ItemId);
        Assert.Equal(20, outcomes.Count);
        Assert.Contains("user3:Created:", outcomes);
        Assert.Contains("user2:Unchanged:", outcomes);
        Assert.Contains("course2:Created:", outcomes);
        Assert.Equal(ImportRunStatus.Completed, (await harness.FindRunAsync(run.ItemId)).Status);
    }

    [Fact]
    public async Task AKindTheSourceCantHave_IsSaidToBeMissing()
    {
        // Arrange
        await using var harness = await MoodleMoveHarness.CreateAsync([People(), Courses(script => script.Count = -1)]);

        // Act
        var run = (await harness.StartAsync(await harness.AddSourceAsync("FIRE"))).Run;
        await harness.WorkAsync();

        // Assert
        var work = await harness.FindWorkAsync(run.ItemId);
        Assert.Equal(MoodleRunStageStatus.NotInSource, work.FindStage("course").Status);
        Assert.Equal(MoodleRunStageStatus.Completed, work.FindStage("user").Status);
        Assert.Equal(10, work.FindStage("user").Total);
    }

    [Fact]
    public async Task EverythingInARun_IsQuiet()
    {
        // Arrange
        var quiet = new List<bool>();
        var people = People(script => script.Carrying = async (_, _) =>
        {
            await Task.Yield();
            quiet.Add(QuietWork.IsActive);
        });
        await using var harness = await MoodleMoveHarness.CreateAsync([people]);

        // Act
        await harness.StartAsync(await harness.AddSourceAsync("FIRE"));
        await harness.WorkAsync();

        // Assert
        Assert.Equal([true, true, true], quiet);
        Assert.False(QuietWork.IsActive);
    }

    private static StubCarrierScript People(Action<StubCarrierScript> configure = null)
        => Script("user", 100, configure);

    private static StubCarrierScript Courses(Action<StubCarrierScript> configure = null)
        => Script("course", 500, configure);

    private static StubCarrierScript Script(string kind, int order, Action<StubCarrierScript> configure)
    {
        var script = new StubCarrierScript { Kind = kind, Order = order };
        configure?.Invoke(script);

        return script;
    }
}
