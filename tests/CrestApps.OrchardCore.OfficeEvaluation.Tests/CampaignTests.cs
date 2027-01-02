using CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

/// <summary>
/// Runs campaigns with workers that do what the test says, without a site.
/// </summary>
public sealed class CampaignTests : IDisposable
{
    private readonly string _path = Directory.CreateTempSubdirectory("office-campaign-").FullName;
    private readonly List<(string Task, int Number)> _asked = [];
    private readonly Lock _lock = new();

    private Func<string, int, CancellationToken, Task<TaskRunRecord>> _run = (task, number, _) => Task.FromResult(Passed(task, number));
    private int _started;
    private int _ended;

    public void Dispose()
        => Directory.Delete(_path, recursive: true);

    [Fact]
    public async Task Campaign_RunsEveryTaskOnceBeforeAnyTwice()
    {
        Assert.Equal(CampaignEnd.Finished, await RunAsync(NewDescription(runs: 2)));

        Assert.Equal([("a", 1), ("b", 1), ("a", 2), ("b", 2)], _asked);
        Assert.Equal(4, new CampaignFolder(_path).ReadRuns().Count(run => run.Passed));
        Assert.Equal((1, 1), (_started, _ended));
    }

    [Fact]
    public async Task CampaignThatWasStopped_GoesOnWithWhatIsLeft()
    {
        using var stop = new CancellationTokenSource();
        _run = (task, number, token) =>
        {
            if ((task, number) == ("a", 2))
            {
                stop.Cancel();
                token.ThrowIfCancellationRequested();
            }

            return Task.FromResult(Passed(task, number));
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(NewDescription(runs: 2), stop: stop));
        Assert.Equal(2, new CampaignFolder(_path).ReadRuns().Count);
        Assert.Equal(_started, _ended);

        _asked.Clear();
        _run = (task, number, _) => Task.FromResult(Passed(task, number));

        Assert.Equal(CampaignEnd.Finished, await RunAsync(NewDescription(runs: 2)));
        Assert.Equal([("a", 2), ("b", 2)], _asked);
    }

    [Fact]
    public async Task RunThatWasStopped_IsDoneAgain_AndItsMoneyIsSpent()
    {
        using var stop = new CancellationTokenSource();
        _run = (_, _, _) =>
        {
            stop.Cancel();

            throw new OfficeWorkerException("It was stopped.", 2m);
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(NewDescription(), stop: stop));

        var folder = new CampaignFolder(_path);
        Assert.Empty(folder.ReadRuns());
        Assert.Equal((RunStatus.Stopped, 2m), folder.ReadRepeatedRuns().Select(run => (run.Status, run.Cost)).Single());

        _run = (task, number, _) => Task.FromResult(Passed(task, number));

        Assert.Equal(CampaignEnd.ReachedLimit, await RunAsync(NewDescription(), limit: 2m));
        Assert.Equal(CampaignEnd.Finished, await RunAsync(NewDescription(), limit: 3m));

        // It says nothing against the provider or the site.
        Assert.Equal((0d, 2m), (folder.ReadResult().InvalidShare, folder.ReadResult().Cost));
    }

    [Fact]
    public async Task HalfWrittenResult_IsNoResult()
    {
        await RunAsync(NewDescription());
        File.Move(Path.Combine(_path, "runs", "b.1.json"), Path.Combine(_path, "runs", "b.1.json.tmp"));
        _asked.Clear();

        await RunAsync(NewDescription());

        Assert.Equal([("b", 1)], _asked);
    }

    [Fact]
    public async Task FolderOfAnotherCampaign_IsRefused()
    {
        await RunAsync(NewDescription());

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(NewDescription() with { Commit = "other", Definitions = new Dictionary<string, string> { ["refundOrder"] = "2" } }));

        Assert.EndsWith("What is different: commit, definitions.", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidRun_IsRepeatedOnce_AndAgainWhenTheCampaignGoesOn()
    {
        _run = (task, number, _) => Task.FromResult(task == "a" || _asked.Count(asked => asked.Task == "b") == 1 ? TaskRunRecord.CreateInvalid(task, number, "The address answered 503.") with { Cost = 1m } : Passed(task, number));

        Assert.Equal(CampaignEnd.LeftInvalid, await RunAsync(NewDescription()));

        var folder = new CampaignFolder(_path);
        Assert.Equal([("a", 1), ("a", 1), ("b", 1), ("b", 1)], _asked);
        Assert.Equal([RunStatus.Invalid, RunStatus.Graded], folder.ReadRuns().Select(run => run.Status));
        Assert.Equal(2, folder.ReadRepeatedRuns().Count);
        Assert.Equal(1, _started);

        _asked.Clear();
        _run = (task, number, _) => Task.FromResult(Passed(task, number));

        // The three tries cost three dollars.
        Assert.Equal(CampaignEnd.ReachedLimit, await RunAsync(NewDescription(), limit: 3m));
        Assert.Empty(_asked);
        Assert.Equal(CampaignEnd.Finished, await RunAsync(NewDescription(), limit: 3.01m));
        Assert.Equal([("a", 1)], _asked);
        Assert.Equal(3, folder.ReadRepeatedRuns().Count);
        Assert.All(folder.ReadRuns(), run => Assert.True(run.Passed));
    }

    [Fact]
    public async Task WorkerThatBreaks_IsReplaced()
    {
        _run = (task, number, _) => _asked.Count == 1 ? throw new OfficeWorkerException("The process is gone.", 0.5m) : Task.FromResult(Passed(task, number));

        Assert.Equal(CampaignEnd.Finished, await RunAsync(NewDescription()));

        Assert.Equal((2, 2), (_started, _ended));
        var broken = Assert.Single(new CampaignFolder(_path).ReadRepeatedRuns());
        Assert.Contains("The process is gone.", broken.InvalidReason, StringComparison.Ordinal);
        Assert.Equal(0.5m, broken.Cost);
        Assert.All(new CampaignFolder(_path).ReadRuns(), run => Assert.True(run.Passed));
    }

    [Fact]
    public async Task Limit_StopsBeforeAnotherRun_AndCountsWhatWasSpentBefore()
    {
        _run = (task, number, _) => Task.FromResult(Passed(task, number) with { Cost = 2m });

        Assert.Equal(CampaignEnd.ReachedLimit, await RunAsync(NewDescription(runs: 3), limit: 5m));
        Assert.Equal(3, _asked.Count);

        Assert.Equal(CampaignEnd.ReachedLimit, await RunAsync(NewDescription(runs: 3), limit: 5m));
        Assert.Equal(3, _asked.Count);

        Assert.Equal(CampaignEnd.Finished, await RunAsync(NewDescription(runs: 3), limit: 100m));
        Assert.Equal(6, _asked.Count);
    }

    [Fact]
    public async Task OnlyInvalidRuns_EndTheCampaign()
    {
        _run = (task, number, _) => Task.FromResult(TaskRunRecord.CreateInvalid(task, number, "The address answered 401."));

        Assert.Equal(CampaignEnd.GaveUp, await RunAsync(NewDescription(runs: 50)));
        Assert.Equal(12, _asked.Count);
    }

    [Fact]
    public async Task Workers_ShareTheRuns()
    {
        var both = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _run = async (task, number, token) =>
        {
            if (_asked.Count == 2)
            {
                both.TrySetResult();
            }

            await both.Task.WaitAsync(token);

            return Passed(task, number);
        };

        Assert.Equal(CampaignEnd.Finished, await RunAsync(NewDescription(runs: 4), workers: 2));
        Assert.Equal((2, 2), (_started, _ended));
        Assert.Equal(8, _asked.Distinct().Count());
    }

    [Theory]
    [InlineData("It is 900-11-2233.", "It is [secret].")]
    [InlineData("It is 900 11 2233, or 900112233", "It is [secret], or [secret]")]
    [InlineData("Order 1900112233", "Order 1900112233")]
    [InlineData("Bearer sk-Live_1/2", "Bearer [secret]")]
    public void Filter_TakesSecretsOut(string text, string expected)
        => Assert.Equal(expected, new SecretFilter(["900-11-2233", "sk-Live_1/2", null]).Clean(text));

    private Task<CampaignEnd> RunAsync(CampaignDescription description, int workers = 1, decimal? limit = null, CancellationTokenSource stop = null)
        => new Campaign(new CampaignFolder(_path), _ =>
        {
            Interlocked.Increment(ref _started);

            return Task.FromResult<IOfficeWorker>(new Worker(this));
        }).RunAsync(description, workers, limit, stop?.Token ?? TestContext.Current.CancellationToken);

    private static TaskRunRecord Passed(string task, int number)
        => new() { Task = task, Number = number, Status = RunStatus.Graded };

    private static CampaignDescription NewDescription(int runs = 1)
        => new() { Model = "scripted", Commit = "abc", Runs = runs, Tasks = new Dictionary<string, CampaignTask> { ["b"] = new("refunds", "second", "2"), ["a"] = new("refunds", "first", "1") }, Definitions = new Dictionary<string, string> { ["refundOrder"] = "1" } };

    private sealed class Worker(CampaignTests test) : IOfficeWorker
    {
        public Task<TaskRunRecord> RunAsync(string task, int number, CancellationToken cancellationToken)
        {
            lock (test._lock)
            {
                test._asked.Add((task, number));
            }

            return test._run(task, number, cancellationToken);
        }

        public ValueTask DisposeAsync()
        {
            Interlocked.Increment(ref test._ended);

            return ValueTask.CompletedTask;
        }
    }
}
