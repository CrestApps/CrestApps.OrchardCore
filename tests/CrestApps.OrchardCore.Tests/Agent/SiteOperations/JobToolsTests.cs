using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent;
using CrestApps.OrchardCore.AI.Agent.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Jobs;
using OrchardCore.Jobs.Models;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Agent.SiteOperations;

/// <summary>
/// The job tools: the registered jobs are listed with their schedules and last run, in local time, and a run of one is
/// queued as <b>Run now</b> does, for a caller who may manage the jobs and holds the permission the job asks for.
/// </summary>
public sealed class JobToolsTests
{
    private const string Reminders = "TestReminders";
    private const string Import = "TestImport";
    private const string Payouts = "TestPayouts";

    private static readonly Permission _payPermission = new("PayTestPeople", LocalizationSource.Create<TestJob>("Pay people"));
    private static readonly DateTime _noonUtc = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ListJobs_ReturnsEachJobWithItsScheduleAndLastRunInLocalTime()
    {
        // Arrange
        var harness = new Harness();
        harness.AddSchedule(Reminders, CreateRun("run-1", Reminders, JobRunStatus.Failed, _noonUtc, error: "The mail server is down."));
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new ListJobsTool(), services);

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var items = json.GetProperty("items").EnumerateArray().ToList();
        var reminders = items.Single(item => item.GetProperty("name").GetString() == Reminders);
        var schedule = Assert.Single(reminders.GetProperty("schedules").EnumerateArray());
        var lastRun = reminders.GetProperty("lastRun");

        Assert.Equal(3, json.GetProperty("total").GetInt32());
        Assert.Equal("America/Denver", json.GetProperty("timeZone").GetString());
        Assert.Equal("Reminders", reminders.GetProperty("title").GetString());
        Assert.True(reminders.GetProperty("canRun").GetBoolean());
        Assert.Equal("0 * * * *", schedule.GetProperty("cron").GetString());
        Assert.True(schedule.GetProperty("enabled").GetBoolean());
        Assert.Equal("2026-12-01T06:00:00-07:00", schedule.GetProperty("nextStartTime").GetString());
        Assert.Equal("Failed", lastRun.GetProperty("status").GetString());
        Assert.Equal("2026-12-01T05:00:00-07:00", lastRun.GetProperty("startTime").GetString());
        Assert.Equal("The mail server is down.", lastRun.GetProperty("errorMessage").GetString());
        Assert.False(lastRun.TryGetProperty("log", out _));
        Assert.DoesNotContain("12:00:00", result);
    }

    [Fact]
    public async Task ListJobs_SaysWhichJobsTheCallerCanRun()
    {
        // Arrange
        var harness = new Harness { Authorize = (permission, _) => permission != _payPermission };
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new ListJobsTool(), services);

        // Assert
        var canRun = AgentToolTestContext.ReadJson(result).GetProperty("items").EnumerateArray()
            .ToDictionary(item => item.GetProperty("name").GetString(), item => item.GetProperty("canRun").GetBoolean());

        Assert.True(canRun[Reminders]);
        Assert.False(canRun[Import]);
        Assert.False(canRun[Payouts]);
    }

    [Theory]
    [InlineData("failed", Reminders)]
    [InlineData("running", Payouts)]
    [InlineData("notScheduled", Import)]
    public async Task ListJobs_WithAStatus_KeepsOnlyTheMatchingJobs(string status, string expected)
    {
        // Arrange
        var harness = new Harness();
        harness.AddSchedule(Reminders, CreateRun("run-1", Reminders, JobRunStatus.Failed, _noonUtc));
        harness.AddSchedule(Payouts, CreateRun("run-2", Payouts, JobRunStatus.Running, _noonUtc));
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new ListJobsTool(), services, new() { ["status"] = status });

        // Assert
        var item = Assert.Single(AgentToolTestContext.ReadJson(result).GetProperty("items").EnumerateArray());

        Assert.Equal(expected, item.GetProperty("name").GetString());
    }

    [Fact]
    public async Task ListJobs_WhenTheAssistantStartedTheLastRun_ReturnsThatRun()
    {
        // Arrange
        var harness = new Harness();
        harness.AddSchedule(Reminders, CreateRun("run-1", Reminders, JobRunStatus.Failed, _noonUtc));
        harness.AssistantRuns[Reminders] = CreateRun("run-2", Reminders, JobRunStatus.Succeeded, _noonUtc.AddMinutes(5));
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new ListJobsTool(), services, new() { ["name"] = Reminders });

        // Assert
        var lastRun = AgentToolTestContext.ReadJson(result).GetProperty("job").GetProperty("lastRun");

        Assert.Equal("run-2", lastRun.GetProperty("runId").GetString());
    }

    [Fact]
    public async Task ListJobs_WhenTheLastScheduledRunWasDeleted_DoesNotReportAnOlderFailure()
    {
        // Arrange
        var harness = new Harness();
        harness.AddSchedule(Reminders, CreateRun("run-2", Reminders, JobRunStatus.Succeeded, _noonUtc));
        harness.Runs.Clear();
        harness.AssistantRuns[Reminders] = CreateRun("run-1", Reminders, JobRunStatus.Failed, _noonUtc.AddHours(-3));
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new ListJobsTool(), services, new() { ["name"] = Reminders });

        // Assert
        var job = AgentToolTestContext.ReadJson(result).GetProperty("job");

        Assert.True(job.GetProperty("lastRunDeleted").GetBoolean());
        Assert.False(job.TryGetProperty("lastRun", out _));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ListJobs_WithARunId_ReturnsTheResultAndLogOnlyToThoseWhoMayManageTheJob(bool mayPay)
    {
        // Arrange
        var harness = new Harness { Authorize = (permission, _) => mayPay || permission != _payPermission };
        var run = CreateRun("run-1", Payouts, JobRunStatus.Succeeded, _noonUtc);
        run.Result = new JsonObject { ["paid"] = 4 };
        run.Log.Add(new JobLogEntry { Utc = _noonUtc, Level = LogLevel.Information, Message = "Paid Jane Doe." });
        harness.Runs[run.RunId] = run;
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new ListJobsTool(), services, new() { ["runId"] = "run-1" });

        // Assert
        var described = AgentToolTestContext.ReadJson(result).GetProperty("run");

        Assert.Equal("Succeeded", described.GetProperty("status").GetString());
        Assert.Equal(mayPay, described.TryGetProperty("result", out _));
        Assert.Equal(mayPay, result.Contains("Jane Doe", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("name", "There is no job named 'Nope'")]
    [InlineData("runId", "There is no run with the ID 'Nope'")]
    [InlineData("status", "The status 'Nope' is not known")]
    public async Task ListJobs_WithAnUnknownValue_SaysSo(string argument, string expected)
    {
        // Arrange
        using var services = new Harness().Build();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new ListJobsTool(), services, new() { [argument] = "Nope" });

        // Assert
        Assert.StartsWith(expected, result);
    }

    [Fact]
    public async Task ListJobs_NeedsThePermissionToViewJobs()
    {
        // Arrange
        using var services = new Harness { Authorize = (permission, _) => permission.Name != OrchardCorePermissions.ViewJobs.Name }.Build();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new ListJobsTool(), services);

        // Assert
        Assert.DoesNotContain(Reminders, result);
    }

    [Fact]
    public async Task RunJob_QueuesAManualRunInTheNameOfTheCaller()
    {
        // Arrange
        var harness = new Harness();
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new RunJobTool(), services, new() { ["name"] = Reminders });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var (jobName, request) = Assert.Single(harness.Requests);

        Assert.Equal(Reminders, jobName);
        Assert.Equal(JobTriggers.Manual, request.Trigger);
        Assert.Equal(AgentToolTestContext.UserName, request.TriggeredBy);
        Assert.Equal("Queued", json.GetProperty("result").GetString());
        Assert.Equal("new-run", json.GetProperty("runId").GetString());
    }

    [Fact]
    public async Task RunJob_WhenARunFromTheChatIsActive_QueuesNoOther()
    {
        // Arrange
        var harness = new Harness();
        harness.AssistantRuns[Reminders] = CreateRun("run-1", Reminders, JobRunStatus.Running, _noonUtc);
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new RunJobTool(), services, new() { ["name"] = Reminders });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Empty(harness.Requests);
        Assert.Equal("AlreadyActive", json.GetProperty("result").GetString());
        Assert.Equal("run-1", json.GetProperty("runId").GetString());
    }

    [Fact]
    public async Task RunJob_ThatCannotBeStartedByHand_RunsNothing()
    {
        // Arrange
        var harness = new Harness();
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new RunJobTool(), services, new() { ["name"] = Import });

        // Assert
        Assert.Contains("can't be started by hand", result);
        Assert.Empty(harness.Requests);
    }

    [Theory]
    [InlineData("ManageJobs", Reminders)]
    [InlineData("ManageJobs", Payouts)]
    [InlineData("PayTestPeople", Payouts)]
    public async Task RunJob_WithoutAPermissionItNeeds_IsRefused(string missing, string jobName)
    {
        // Arrange
        var harness = new Harness { Authorize = (permission, _) => permission.Name != missing };
        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeCheckedAsync(new RunJobTool(), services, new() { ["name"] = jobName });

        // Assert
        Assert.DoesNotContain("new-run", result);
        Assert.Empty(harness.Requests);
    }

    [Fact]
    public async Task RunJob_RefusesAnUnknownJobAndAForbiddenOneAlike()
    {
        // Arrange
        using var services = new Harness { Authorize = (permission, _) => permission != _payPermission }.Build();

        // Act
        var unknown = await AgentToolTestContext.InvokeCheckedAsync(new RunJobTool(), services, new() { ["name"] = "Nope" });
        var forbidden = await AgentToolTestContext.InvokeCheckedAsync(new RunJobTool(), services, new() { ["name"] = Payouts });

        // Assert
        Assert.Equal(unknown.Replace("Nope", Payouts, StringComparison.Ordinal), forbidden);
    }

    private static JobRun CreateRun(string runId, string jobName, JobRunStatus status, DateTime utc, string error = null)
        => new()
        {
            RunId = runId,
            JobName = jobName,
            Status = status,
            Trigger = JobTriggers.Schedule,
            CreatedUtc = utc,
            StartedUtc = utc,
            CompletedUtc = status is JobRunStatus.Running ? null : utc.AddSeconds(2),
            Error = error,
        };

    private sealed class Harness
    {
        public Func<Permission, object, bool> Authorize { get; init; }

        public Dictionary<string, JobRun> Runs { get; } = [];

        // The last run the assistant started, by job.
        public Dictionary<string, JobRun> AssistantRuns { get; } = [];

        public List<(string JobName, JobRequest Request)> Requests { get; } = [];

        private readonly List<JobSchedule> _schedules = [];

        public void AddSchedule(string jobName, JobRun lastRun)
        {
            Runs[lastRun.RunId] = lastRun;

            _schedules.Add(new JobSchedule
            {
                ScheduleId = jobName,
                JobName = jobName,
                Cron = "0 * * * *",
                NextOccurrenceTimeZoneId = "America/Denver",
                NextOccurrenceUtc = lastRun.CreatedUtc.AddHours(1),
                LastOccurrenceUtc = lastRun.CreatedUtc,
                LastRunId = lastRun.RunId,
            });
        }

        public ServiceProvider Build()
        {
            var services = AgentToolTestContext.CreateServices(authorize: Authorize);

            services.AddLocalization();
            services.AddSingleton(CreateDenverClock());

            services.Configure<JobOptions>(options =>
            {
                options.AddJob<TestJob>(Reminders, job =>
                {
                    job.Title = LocalizationSource.Create<TestJob>("Reminders");
                    job.Description = LocalizationSource.Create<TestJob>("Sends the reminders that are due.");
                    job.Schedule = "0 * * * *";
                    job.KeepSucceededRuns = false;
                });
                options.AddJob<TestJob>(Import);
                options.AddJob<TestJob>(Payouts, job =>
                {
                    job.AllowManualRun = true;
                    job.Permission = _payPermission;
                });
            });

            var scheduleManager = new Mock<IJobScheduleManager>();
            scheduleManager.Setup(manager => manager.ListAsync()).ReturnsAsync(_schedules);
            services.AddSingleton(scheduleManager.Object);

            var jobManager = new Mock<IJobManager>();
            jobManager.Setup(manager => manager.GetAsync(It.IsAny<string>()))
                .ReturnsAsync((string runId) => Runs.GetValueOrDefault(runId));
            jobManager.Setup(manager => manager.FindLastAsync(It.IsAny<string>(), JobToolSupport.DeduplicationKey))
                .ReturnsAsync((string jobName, string _) => AssistantRuns.GetValueOrDefault(jobName));
            jobManager.Setup(manager => manager.FindActiveAsync(It.IsAny<string>(), JobToolSupport.DeduplicationKey))
                .ReturnsAsync((string jobName, string _) => AssistantRuns.GetValueOrDefault(jobName) is { IsCompleted: false } run ? run : null);
            jobManager.Setup(manager => manager.EnqueueAsync(It.IsAny<string>(), It.IsAny<object>(), It.IsAny<Action<JobRequest>>()))
                .ReturnsAsync((string jobName, object _, Action<JobRequest> configure) =>
                {
                    var request = new JobRequest();
                    configure?.Invoke(request);
                    Requests.Add((jobName, request));

                    return new JobRun { RunId = "new-run", JobName = jobName, Status = JobRunStatus.Queued, CreatedUtc = _noonUtc };
                });
            services.AddSingleton(jobManager.Object);

            return services.BuildServiceProvider();
        }

        private static ILocalClock CreateDenverClock()
        {
            var localClock = new Mock<ILocalClock>();
            localClock.Setup(clock => clock.GetLocalTimeZoneAsync()).ReturnsAsync(Mock.Of<ITimeZone>(zone => zone.TimeZoneId == "America/Denver"));
            localClock.Setup(clock => clock.ConvertToLocalAsync(It.IsAny<DateTimeOffset>()))
                .ReturnsAsync((DateTimeOffset value) => value.ToOffset(TimeSpan.FromHours(-7)));

            return localClock.Object;
        }
    }

    private sealed class TestJob : IJob
    {
        public Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken)
            => Task.CompletedTask;
    }
}
