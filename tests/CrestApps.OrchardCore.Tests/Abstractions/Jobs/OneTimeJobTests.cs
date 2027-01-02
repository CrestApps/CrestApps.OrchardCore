using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Jobs;

namespace CrestApps.OrchardCore.Tests.Abstractions.Jobs;

public sealed class OneTimeJobTests
{
    [Fact]
    public async Task TheSchedule_StaysOnUntilTheLastBatch_AndIsThenTurnedOff()
    {
        // Arrange
        var schedules = new FakeJobScheduleManager(UpgradeJob.Name);
        await using var services = CreateServices(schedules);

        // Act
        await new UpgradeJob(done: false).RunAsync(services, TestContext.Current.CancellationToken);
        var enabledAfterABatch = schedules.IsEnabled(UpgradeJob.Name);
        await new UpgradeJob(done: true).RunAsync(services, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(enabledAfterABatch);
        Assert.False(schedules.IsEnabled(UpgradeJob.Name));
    }

    [Fact]
    public async Task ABatchThatFails_LeavesTheScheduleOn()
    {
        // Arrange
        var schedules = new FakeJobScheduleManager(UpgradeJob.Name);
        await using var services = CreateServices(schedules);

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => new UpgradeJob(done: null).RunAsync(services, TestContext.Current.CancellationToken));

        // Assert
        Assert.True(schedules.IsEnabled(UpgradeJob.Name));
    }

    [Fact]
    public async Task ASchedule_ThatIsOffAlready_IsNotSavedAgain()
    {
        // Arrange
        var schedules = new FakeJobScheduleManager(UpgradeJob.Name);
        await using var services = CreateServices(schedules);

        // Act
        await new UpgradeJob(done: true).RunAsync(services, TestContext.Current.CancellationToken);
        await new UpgradeJob(done: true).RunAsync(services, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, schedules.Saves);
    }

    private static ServiceProvider CreateServices(IJobScheduleManager schedules)
        => new ServiceCollection()
            .AddLogging()
            .AddSingleton(schedules)
            .BuildServiceProvider();

    private sealed class UpgradeJob : OneTimeJob
    {
        public const string Name = "Upgrade";

        private readonly bool? _done;

        public UpgradeJob(bool? done)
        {
            _done = done;
        }

        public override TimeSpan LockExpiration => TimeSpan.FromMinutes(1);

        protected override string JobName => Name;

        protected override Task<bool> ExecuteBatchAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
            => Task.FromResult(_done ?? throw new TimeoutException());
    }
}
