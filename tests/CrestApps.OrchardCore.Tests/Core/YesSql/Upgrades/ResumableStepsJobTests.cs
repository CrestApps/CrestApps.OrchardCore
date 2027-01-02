using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Documents;
using OrchardCore.Jobs;

namespace CrestApps.OrchardCore.Tests.Core.YesSql.Upgrades;

public sealed class ResumableStepsJobTests
{
    private readonly InMemoryDocumentManager<ResumableStepsDocument> _documents = new();
    private readonly FakeJobScheduleManager _schedules = new(ResumableStepsJob.Name);

    [Fact]
    public async Task ARun_WithNothingPending_TurnsTheScheduleOff_AndTheNextRequestTurnsItOn()
    {
        // Arrange
        await using var services = CreateServices();

        // Act
        await new ResumableStepsJob().RunAsync(services, TestContext.Current.CancellationToken);
        var enabledWhenIdle = _schedules.IsEnabled(ResumableStepsJob.Name);
        await services.GetRequiredService<ResumableSteps>().RequestAsync("step");

        // Assert
        Assert.False(enabledWhenIdle);
        Assert.True(_schedules.IsEnabled(ResumableStepsJob.Name));
    }

    [Fact]
    public async Task APendingStep_KeepsTheScheduleOn()
    {
        // Arrange
        await using var services = CreateServices();
        await services.GetRequiredService<ResumableSteps>().RequestAsync("step");

        // Act
        await new ResumableStepsJob().RunAsync(services, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(_schedules.IsEnabled(ResumableStepsJob.Name));
    }

    [Fact]
    public async Task AScheduleSomebodyTurnedOff_StaysOff()
    {
        // Arrange
        await using var services = CreateServices();
        await _schedules.SaveAsync(new() { ScheduleId = ResumableStepsJob.Name, JobName = ResumableStepsJob.Name, IsEnabled = false });

        // Act
        await services.GetRequiredService<ResumableSteps>().RequestAsync("step");

        // Assert
        Assert.False(_schedules.IsEnabled(ResumableStepsJob.Name));
    }

    [Fact]
    public async Task AScheduleSomebodyTurnedOff_StaysOff_AfterARunStartedByHand()
    {
        // Arrange
        await using var services = CreateServices();
        await _schedules.SaveAsync(new() { ScheduleId = ResumableStepsJob.Name, JobName = ResumableStepsJob.Name, IsEnabled = false });

        // Act
        await new ResumableStepsJob().RunAsync(services, TestContext.Current.CancellationToken);
        await services.GetRequiredService<ResumableSteps>().RequestAsync("step");

        // Assert
        Assert.False(_schedules.IsEnabled(ResumableStepsJob.Name));
    }

    [Fact]
    public async Task AJobThatPausedItself_IsStillTurnedOn_AfterAnotherIdleRun()
    {
        // Arrange
        await using var services = CreateServices();
        await new ResumableStepsJob().RunAsync(services, TestContext.Current.CancellationToken);

        // Act
        await new ResumableStepsJob().RunAsync(services, TestContext.Current.CancellationToken);
        await services.GetRequiredService<ResumableSteps>().RequestAsync("step");

        // Assert
        Assert.True(_schedules.IsEnabled(ResumableStepsJob.Name));
    }

    // The step isn't registered, as when its feature was turned off, so it stays pending.
    private ServiceProvider CreateServices()
        => new ServiceCollection()
            .AddLogging()
            .AddSingleton<IDocumentManager<ResumableStepsDocument>>(_documents)
            .AddSingleton<IJobScheduleManager>(_schedules)
            .AddSingleton<ResumableSteps>()
            .BuildServiceProvider();
}
