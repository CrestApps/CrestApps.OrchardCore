using System.Diagnostics;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;
using OrchardCore.Jobs.Models;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// Jobs that change the same records take turns, with Orchard Core's own queue: one that finds the lock taken leaves its
/// place on the server, and runs once the lock is free.
/// </summary>
public sealed class JobTurnTests : IClassFixture<LatePaymentsFixture>
{
    private const string JobName = "CheckoutReconciliation";
    private const string ScheduleKey = "Schedule:turns";

    private readonly LatePaymentsFixture _site;

    public JobTurnTests(LatePaymentsFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task AJobWhoseLockIsTaken_IsQueuedAgain_AndRunsOnceItIsFree()
    {
        // Arrange: another job holds the lock.
        var (locker, locked) = await _site.InTenantAsync(services => services.GetRequiredService<IDistributedLock>()
            .TryAcquireLockAsync(ExclusiveJob.GetLockKey(CheckoutJobLocks.PaidOrders), TimeSpan.Zero, TimeSpan.FromMinutes(5)));
        Assert.True(locked);

        JobRun waiting;

        await using (locker)
        {
            // Act 1
            var first = await EnqueueAsync();
            await WaitUntilEndedAsync(first.RunId);
            waiting = await FindActiveAsync();

            // Assert 1: it waits in the queue, and the next time of its schedule doesn't add another one.
            Assert.Equal(JobRunStatus.Queued, waiting?.Status);
            Assert.True(waiting.DueUtc > waiting.CreatedUtc);
            Assert.Equal(waiting.RunId, (await EnqueueAsync()).RunId);
        }

        // Act 2
        var ended = await WaitUntilEndedAsync(waiting.RunId);

        // Assert 2: a run that found the lock taken would have left another one in the queue.
        Assert.Null(await FindActiveAsync());
        Assert.True(ended is null or { Status: JobRunStatus.Succeeded }, $"The run ended as {ended?.Status}: {ended?.Error}");
    }

    private Task<JobRun> EnqueueAsync()
        => _site.InTenantAsync(services => services.GetRequiredService<IJobManager>().EnqueueAsync(JobName, null, request => request.DeduplicationKey = ScheduleKey));

    private Task<JobRun> FindActiveAsync()
        => _site.InTenantAsync(services => services.GetRequiredService<IJobManager>().FindActiveAsync(JobName, ScheduleKey));

    // A run of this job is deleted when it succeeds.
    private async Task<JobRun> WaitUntilEndedAsync(string runId)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(250));
        var elapsed = Stopwatch.StartNew();

        while (true)
        {
            var run = await _site.InTenantAsync(services => services.GetRequiredService<IJobManager>().GetAsync(runId));

            if (run is null || run.IsCompleted)
            {
                return run;
            }

            Assert.True(elapsed.Elapsed < TimeSpan.FromMinutes(2), $"The run is still {run.Status}.");
            await timer.WaitForNextTickAsync(TestContext.Current.CancellationToken);
        }
    }
}
