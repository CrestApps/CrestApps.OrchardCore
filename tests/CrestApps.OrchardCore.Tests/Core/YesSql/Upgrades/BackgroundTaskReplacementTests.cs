using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.BackgroundTasks;
using OrchardCore.BackgroundTasks.Models;
using OrchardCore.BackgroundTasks.Services;
using OrchardCore.Documents;
using OrchardCore.Environment.Cache;
using OrchardCore.Jobs;
using OrchardCore.Jobs.Models;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Core.YesSql.Upgrades;

/// <summary>
/// A job that replaced a background task starts with the settings the site had given the task.
/// </summary>
public sealed class BackgroundTaskReplacementTests
{
    private const string TaskName = "Contoso.Tasks.ChargeCardsBackgroundTask";
    private const string DefaultCron = "0 3 * * *";

    private static readonly DateTime _now = new(2026, 12, 27, 9, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(false, DefaultCron, DefaultCron)]
    [InlineData(true, "*/20 * * * *", "*/20 * * * *")]
    [InlineData(false, "not a schedule", DefaultCron)]
    public async Task AChangedTask_GivesItsSettingsToTheJob(bool enabled, string schedule, string expected)
    {
        // Arrange
        var saved = new List<JobSchedule>();
        await using var services = CreateServices(CreateScheduleManager(saved));
        await SaveSettingsAsync(services, TaskName, enabled, schedule);

        // Act
        await ActivateAsync(services);

        // Assert
        var job = Assert.Single(saved);
        Assert.Equal(ChargeCardsJob.Name, job.ScheduleId);
        Assert.Equal(ChargeCardsJob.Name, job.JobName);
        Assert.Equal(expected, job.Cron);
        Assert.Equal(enabled, job.IsEnabled);
        Assert.True(job.IsDeclared);
        Assert.Equal(_now, job.CreatedUtc);
    }

    [Fact]
    public async Task AJobThatHasASchedule_KeepsIt()
    {
        // Arrange
        var saved = new List<JobSchedule>();
        await using var services = CreateServices(CreateScheduleManager(saved, new JobSchedule { ScheduleId = ChargeCardsJob.Name }));
        await SaveSettingsAsync(services, TaskName, enabled: false, DefaultCron);

        // Act
        await ActivateAsync(services);

        // Assert
        Assert.Empty(saved);
    }

    [Fact]
    public async Task ATaskNoOneChanged_LeavesTheJobToItsDefaults()
    {
        // Arrange
        var saved = new List<JobSchedule>();
        await using var services = CreateServices(CreateScheduleManager(saved));
        await SaveSettingsAsync(services, "Contoso.Tasks.AnotherBackgroundTask", enabled: false, DefaultCron);

        // Act
        await ActivateAsync(services);

        // Assert
        Assert.Empty(saved);
    }

    [Fact]
    public async Task WithoutTheBackgroundTasksFeature_NothingHappens()
    {
        // Arrange
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddOptions()
            .AddSingleton(Mock.Of<IClock>())
            .ReplaceBackgroundTask(ChargeCardsJob.Name, TaskName)
            .BuildServiceProvider();

        // Act & Assert
        await ActivateAsync(services);
    }

    private static async Task ActivateAsync(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();

        await Assert.Single(scope.ServiceProvider.GetServices<IModularTenantEvents>()).ActivatedAsync();
    }

    private static Task SaveSettingsAsync(ServiceProvider services, string name, bool enabled, string schedule)
        => services.GetRequiredService<BackgroundTaskManager>().UpdateAsync(name, new BackgroundTaskSettings { Name = name, Enable = enabled, Schedule = schedule });

    private static IJobScheduleManager CreateScheduleManager(List<JobSchedule> saved, JobSchedule existing = null)
    {
        var schedules = new Mock<IJobScheduleManager>();
        schedules.Setup(manager => manager.GetAsync(ChargeCardsJob.Name)).ReturnsAsync(existing);
        schedules.Setup(manager => manager.IsValidCron(It.IsAny<string>())).Returns((string cron) => cron.Contains('*'));
        schedules.Setup(manager => manager.SaveAsync(It.IsAny<JobSchedule>())).Callback<JobSchedule>(saved.Add).Returns(Task.CompletedTask);

        return schedules.Object;
    }

    private static ServiceProvider CreateServices(IJobScheduleManager schedules)
    {
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(_now);

        return new ServiceCollection()
            .AddLogging()
            .AddSingleton(clock.Object)
            .AddSingleton(schedules)
            .AddSingleton(Mock.Of<ISignal>())
            .AddSingleton<IDocumentManager<BackgroundTaskDocument>, InMemoryDocumentManager<BackgroundTaskDocument>>()
            .AddSingleton<BackgroundTaskManager>()
            .AddJob<ChargeCardsJob>(ChargeCardsJob.Name, job => job.Schedule = DefaultCron)
            .ReplaceBackgroundTask(ChargeCardsJob.Name, TaskName)
            .BuildServiceProvider();
    }

    private sealed class ChargeCardsJob : IJob
    {
        public const string Name = "ChargeCards";

        public Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }
}
