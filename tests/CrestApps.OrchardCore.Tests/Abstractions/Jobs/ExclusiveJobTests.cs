using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking.Distributed;

namespace CrestApps.OrchardCore.Tests.Abstractions.Jobs;

public sealed class ExclusiveJobTests
{
    private static readonly string _lockKey = $"Job:{typeof(TestJob).FullName}";

    [Fact]
    public async Task ARun_WhileAnotherOneExecutes_DoesNothing()
    {
        // Arrange
        var distributedLock = new KeyedDistributedLock();
        await using var services = CreateServices(distributedLock);
        var executing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runs = 0;
        var job = new TestJob(async (_, _) =>
        {
            Interlocked.Increment(ref runs);
            executing.TrySetResult();
            await release.Task;
        });

        // Act
        var first = job.RunAsync(services, TestContext.Current.CancellationToken);
        await executing.Task;
        var second = await job.RunAsync(services, TestContext.Current.CancellationToken);
        release.SetResult();
        await first;

        // Assert
        Assert.Equal(1, runs);
        Assert.Contains(second.Entries, entry => entry.Level == LogLevel.Warning);
    }

    [Fact]
    public async Task ARun_AfterAnotherOneEnded_Executes()
    {
        // Arrange
        await using var services = CreateServices(new KeyedDistributedLock());
        var runs = 0;
        var job = new TestJob((_, _) =>
        {
            runs++;

            return Task.CompletedTask;
        });

        // Act
        await job.RunAsync(services, TestContext.Current.CancellationToken);
        await job.RunAsync(services, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(2, runs);
    }

    [Fact]
    public async Task ARun_ThatFails_ReleasesTheLock_AndFailsTheJob()
    {
        // Arrange
        var distributedLock = new KeyedDistributedLock();
        await using var services = CreateServices(distributedLock);
        var job = new TestJob((_, _) => throw new InvalidOperationException("The card was declined."));

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => job.RunAsync(services, TestContext.Current.CancellationToken));

        // Assert
        Assert.False(await distributedLock.IsLockAcquiredAsync(_lockKey));
    }

    [Fact]
    public async Task TheItemsOfARun_AreInItsLogAndResult()
    {
        // Arrange
        await using var services = CreateServices(new KeyedDistributedLock());
        var job = new TestJob((_, run) =>
        {
            run.AddItems(3, "sent");

            return Task.CompletedTask;
        });

        // Act
        var context = await job.RunAsync(services, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains((LogLevel.Information, "sent: 3"), context.Entries);
        Assert.Equal(3, Assert.IsAssignableFrom<IReadOnlyDictionary<string, long>>(context.Result)["sent"]);
    }

    [Fact]
    public async Task ARun_ThatReportsAnError_FailsOnceItsWorkIsDone()
    {
        // Arrange
        var distributedLock = new KeyedDistributedLock();
        await using var services = CreateServices(distributedLock);
        var context = new TestJobExecutionContext(services);
        var error = new InvalidOperationException("One could not be sent.");
        var job = new TestJob((_, run) =>
        {
            run.ReportError(error);
            run.AddItems(3, "sent");

            return Task.CompletedTask;
        });

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => job.ExecuteAsync(context, TestContext.Current.CancellationToken));

        // Assert
        Assert.Same(error, exception.InnerException);
        Assert.Contains((LogLevel.Information, "sent: 3"), context.Entries);
        Assert.False(await distributedLock.IsLockAcquiredAsync(_lockKey));
    }

    [Fact]
    public async Task TheWorkOfARun_IsCommittedBeforeTheLockIsReleased()
    {
        // Arrange
        var distributedLock = new KeyedDistributedLock();
        ShellContext shellContext = null;
        var shellHost = new Mock<IShellHost>();
        shellHost.Setup(host => host.GetScopeAsync(It.IsAny<ShellSettings>())).ReturnsAsync(() => new ShellScope(shellContext));
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<IDistributedLock>(distributedLock)
            .AddSingleton(shellHost.Object)
            .BuildServiceProvider();
        shellContext = new ShellContext { Settings = new ShellSettings { Name = "Default" }, ServiceProvider = services, IsActivated = true };
        bool? lockedWhenCommitted = null;
        var job = new TestJob((_, _) =>
        {
            ShellScope.RegisterBeforeDispose(async _ => lockedWhenCommitted = await distributedLock.IsLockAcquiredAsync(_lockKey));

            return Task.CompletedTask;
        });

        // Act
        await new ShellScope(shellContext).UsingAsync(scope => job.RunAsync(scope.ServiceProvider, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(lockedWhenCommitted);
        Assert.False(await distributedLock.IsLockAcquiredAsync(_lockKey));
    }

    private static ServiceProvider CreateServices(IDistributedLock distributedLock)
        => new ServiceCollection()
            .AddLogging()
            .AddSingleton(distributedLock)
            .BuildServiceProvider();

    private sealed class TestJob : ExclusiveJob
    {
        private readonly Func<IServiceProvider, MeasuredTaskRun, Task> _work;

        public TestJob(Func<IServiceProvider, MeasuredTaskRun, Task> work)
        {
            _work = work;
        }

        public override TimeSpan LockExpiration => TimeSpan.FromMinutes(1);

        protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
            => _work(serviceProvider, run);
    }
}
