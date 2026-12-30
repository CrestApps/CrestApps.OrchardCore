using System.Text.Json.Nodes;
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
using OrchardCore.Jobs;
using OrchardCore.Jobs.Models;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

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
    public async Task JobsThatShareALock_TakeTurns()
    {
        // Arrange
        await using var services = CreateServices(new KeyedDistributedLock());
        var executing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<string>();
        var first = new SharedLockJob(async () =>
        {
            executing.SetResult();
            await release.Task;
            order.Add("first");
        });
        var second = new SharedLockJob(() =>
        {
            order.Add("second");

            return Task.CompletedTask;
        });

        // Act
        var firstRun = first.RunAsync(services, TestContext.Current.CancellationToken);
        await executing.Task;
        var secondRun = second.RunAsync(services, TestContext.Current.CancellationToken);
        var waits = !secondRun.IsCompleted;
        release.SetResult();
        await Task.WhenAll(firstRun, secondRun);

        // Assert
        Assert.True(waits);
        Assert.Equal(["first", "second"], order);
    }

    /// <summary>
    /// A run that waits counts against the limit of its server, so waiting ones could keep urgent jobs of any site from
    /// starting.
    /// </summary>
    [Fact]
    public async Task ARun_ThatFindsTheSharedLockTaken_LeavesItsPlace_AndIsQueuedAgain()
    {
        // Arrange
        var now = new DateTime(2026, 12, 30, 10, 0, 0, DateTimeKind.Utc);
        var distributedLock = new Mock<IDistributedLock>();
        distributedLock.Setup(value => value.TryAcquireLockAsync("Job:Shared", It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>())).ReturnsAsync((null, false));
        var request = new JobRequest();
        var parameters = new JsonObject { ["File"] = "a" };
        var manager = new Mock<IJobManager>();
        manager
            .Setup(value => value.EnqueueAsync("SharedLock", parameters, It.IsAny<Action<JobRequest>>()))
            .Callback((string _, object _, Action<JobRequest> configure) => configure(request))
            .ReturnsAsync(new JobRun());
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(distributedLock.Object)
            .AddSingleton(manager.Object)
            .AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == now))
            .BuildServiceProvider();
        var ran = false;
        var job = new SharedLockJob(() =>
        {
            ran = true;

            return Task.CompletedTask;
        });
        var context = new Mock<JobExecutionContext>();
        context.SetupGet(value => value.ServiceProvider).Returns(services);
        context.SetupGet(value => value.Run).Returns(new JobRun
        {
            JobName = "SharedLock",
            Parameters = parameters,
            ScheduleId = "schedule",
            DeduplicationKey = "Schedule:schedule",
            Trigger = "Schedule",
        });

        // Act
        await job.ExecuteAsync(context.Object, TestContext.Current.CancellationToken);
        var next = new JobRun();
        request.Alter(next);

        // Assert
        Assert.False(ran);
        distributedLock.Verify(value => value.TryAcquireLockAsync("Job:Shared", It.Is<TimeSpan>(timeout => timeout <= TimeSpan.FromSeconds(5)), TimeSpan.FromMinutes(1)));
        Assert.InRange(request.DueUtc.Value, now.AddSeconds(10), now.AddSeconds(20));
        Assert.Equal("schedule", request.ScheduleId);
        Assert.Equal("Schedule", request.Trigger);

        // The key of the schedule goes on the run, as asking for it would return the run that is still executing.
        Assert.Null(request.DeduplicationKey);
        Assert.Equal("Schedule:schedule", next.DeduplicationKey);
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
    public async Task ARun_ThatFails_LogsWhy_AndKeepsItOutOfWhatIsStored()
    {
        // Arrange
        var logger = new RecordingLogger();
        var factory = new Mock<ILoggerFactory>();
        factory.Setup(value => value.CreateLogger(It.IsAny<string>())).Returns(logger);
        await using var services = new ServiceCollection()
            .AddSingleton(factory.Object)
            .AddSingleton<IDistributedLock>(new KeyedDistributedLock())
            .BuildServiceProvider();
        var error = new TimeoutException("Server=db;Password=secret");
        var job = new TestJob((_, _) => throw error);

        // Act
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => job.RunAsync(services, TestContext.Current.CancellationToken));

        // Assert: Orchard Core stores the message and the whole text of what is thrown.
        Assert.Contains(nameof(TimeoutException), exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", exception.ToString(), StringComparison.Ordinal);
        Assert.Same(error, Assert.Single(logger.Errors));
    }

    [Fact]
    public async Task ARun_ThatIsCanceled_EndsAsCanceled()
    {
        // Arrange
        await using var services = CreateServices(new KeyedDistributedLock());
        using var cancellation = new CancellationTokenSource();
        var job = new TestJob(async (_, _) =>
        {
            await cancellation.CancelAsync();
            cancellation.Token.ThrowIfCancellationRequested();
        });

        // Act & Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => job.RunAsync(services, cancellation.Token));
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
        Assert.DoesNotContain(error.Message, exception.ToString(), StringComparison.Ordinal);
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

    private sealed class RecordingLogger : ILogger
    {
        public List<Exception> Errors { get; } = [];

        public IDisposable BeginScope<TState>(TState state)
            => null;

        public bool IsEnabled(LogLevel logLevel)
            => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        {
            if (logLevel == LogLevel.Error)
            {
                Errors.Add(exception);
            }
        }
    }

    private sealed class SharedLockJob : ExclusiveJob
    {
        private readonly Func<Task> _work;

        public SharedLockJob(Func<Task> work)
        {
            _work = work;
        }

        public override TimeSpan LockExpiration => TimeSpan.FromMinutes(1);

        protected override string LockName => "Shared";

        protected override bool TakesTurns => true;

        protected override Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
            => _work();
    }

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
