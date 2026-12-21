using System.Text.Json;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.FollowUps.Core.Indexes;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Migrations;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Indexes;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.FollowUps;

/// <summary>
/// Follow-ups on a real SQLite store and the leased work queue: a step is sent once when it is due and inside the send
/// window, a failed step is tried again without being sent twice, and pause, resume and cancel hold, move and stop the
/// steps still to come.
/// </summary>
public sealed class FollowUpProcessorTests : IAsyncLifetime
{
    private const string Kind = "TestFollowUp";
    private const string ObservedKind = "ObservedFollowUp";

    private static readonly RecordRef _subject = new("Estimate", "est-1");

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"follow-ups-{Guid.NewGuid():N}.db");
    private readonly MutableClock _clock = new();
    private readonly TestKindCatalog _kinds = new();
    private readonly CountingHandler _handler = new();
    private readonly RecordingObserver _observer = new();
    private IStore _store;
    private ServiceProvider _provider;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration =>
        {
            configuration.UseSqLite($"Data Source={_databasePath};Pooling=False");
            configuration.ContentSerializer = new global::YesSql.Serialization.DefaultContentJsonSerializer(JOptions.Default);
        });
        _store.RegisterIndexes(new IIndexProvider[] { new FollowUpIndexProvider(), new LeasedWorkItemIndexProvider<FollowUp>(FollowUpsConstants.CollectionName) });

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(FollowUpsConstants.CollectionName, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);

            Assert.Equal(1, await new FollowUpsMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync());

            await transaction.CommitAsync(cancellationToken);
        }

        var site = new Mock<ISite>();
        site.Setup(value => value.TimeZoneId).Returns("America/Los_Angeles");

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddSingleton(_store);
        services.AddScoped(_ => _store.CreateSession());
        services.AddSingleton<IClock>(_clock);
        services.AddSingleton(siteService.Object);
        services.AddSingleton<IFollowUpKindCatalog>(_kinds);
        services.AddSingleton(_handler);
        services.AddSingleton<IFollowUpObserver>(new FailingObserver());
        services.AddSingleton<IFollowUpObserver>(_observer);
        services.AddFollowUpsCore();

        _provider = services.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);
    }

    [Fact]
    public async Task RunDue_SendsEachStepOnce_WhenItIsDue()
    {
        // Arrange: Thursday 15 January 2026, 10:00 in Los Angeles; steps after 2 and 5 days.
        var followUp = await ScheduleAsync();

        // Act: nothing is due yet; then two days pass and the queue runs twice.
        Assert.Equal(0, await RunDueAsync());
        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        await RunDueAsync();
        await RunDueAsync();

        // Assert
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(1, _handler.Calls);
        Assert.Equal([FollowUpStepStatus.Sent, FollowUpStepStatus.Scheduled], stored.Steps.Select(step => step.Status));
        Assert.Equal(FollowUpState.Active, stored.State);
        Assert.Equal(LeasedWorkItemStatus.Pending, stored.Status);
        Assert.Equal(stored.Steps[1].DueUtc, stored.NextAttemptUtc);

        // Act: the last step.
        _clock.UtcNow = _clock.UtcNow.AddDays(3);
        await RunDueAsync();

        // Assert
        stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(2, _handler.Calls);
        Assert.Equal(FollowUpState.Completed, stored.State);
        Assert.Equal(LeasedWorkItemStatus.Completed, stored.Status);
    }

    [Fact]
    public async Task RunDue_TriesAFailedStepAgain_AndSendsItOnce()
    {
        // Arrange
        var followUp = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        _handler.Failures = 1;

        // Act: the first try throws.
        await RunDueAsync();

        // Assert
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(FollowUpStepStatus.Scheduled, stored.Steps[0].Status);
        Assert.Equal(1, stored.AttemptCount);
        Assert.True(stored.NextAttemptUtc > _clock.UtcNow);

        // Act: after the back-off it is sent, and a later run sends nothing more.
        _clock.UtcNow = stored.NextAttemptUtc;
        await RunDueAsync();
        await RunDueAsync();

        // Assert
        stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(2, _handler.Calls);
        Assert.Equal(1, _handler.Sent);
        Assert.Equal(FollowUpStepStatus.Sent, stored.Steps[0].Status);
        Assert.Equal(0, stored.AttemptCount);
    }

    [Fact]
    public async Task RunDue_WaitsForTheSendWindow()
    {
        // Arrange: the first step falls due on Saturday 17 January at 10:00; the window closes at 9:00.
        _kinds.Settings.SendWindow = new FollowUpSendWindow { From = TimeSpan.FromHours(7), To = TimeSpan.FromHours(9) };
        var followUp = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(2);

        // Act
        await RunDueAsync();

        // Assert: it waits for 7:00 the next morning, which is 15:00 UTC.
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(0, _handler.Calls);
        Assert.Equal(new DateTime(2026, 1, 18, 15, 0, 0, DateTimeKind.Utc), stored.NextAttemptUtc);
        Assert.Equal(LeasedWorkItemStatus.Pending, stored.Status);

        // Act: the window opens.
        _clock.UtcNow = stored.NextAttemptUtc;
        await RunDueAsync();

        // Assert
        Assert.Equal(1, _handler.Calls);
    }

    [Fact]
    public async Task Pause_HoldsTheSteps_AndResumeMovesThemLater()
    {
        // Arrange
        var followUp = await ScheduleAsync();
        var firstDue = followUp.Steps[0].DueUtc;
        _clock.UtcNow = _clock.UtcNow.AddDays(1);

        // Act: paused for three days, past the first step.
        Assert.Equal(1, await WithServiceAsync(service => service.PauseAsync(Kind, _subject, "On hold.", TestContext.Current.CancellationToken)));
        _clock.UtcNow = _clock.UtcNow.AddDays(3);
        await RunDueAsync();

        // Assert
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(0, _handler.Calls);
        Assert.Equal(FollowUpState.Paused, stored.State);
        Assert.Equal("On hold.", stored.StateReason);

        // Act
        Assert.Equal(1, await WithServiceAsync(service => service.ResumeAsync(Kind, _subject, TestContext.Current.CancellationToken)));
        await RunDueAsync();

        // Assert: the steps moved three days later, so nothing is due yet.
        stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(0, _handler.Calls);
        Assert.Equal(FollowUpState.Active, stored.State);
        Assert.Equal(firstDue.AddDays(3), stored.Steps[0].DueUtc);
        Assert.Equal(stored.Steps[0].DueUtc, stored.NextAttemptUtc);

        // Act
        _clock.UtcNow = stored.Steps[0].DueUtc;
        await RunDueAsync();

        // Assert
        Assert.Equal(1, _handler.Calls);
    }

    [Fact]
    public async Task Cancel_StopsTheStepsStillToCome()
    {
        // Arrange
        var followUp = await ScheduleAsync();

        // Act
        Assert.Equal(1, await WithServiceAsync(service => service.CancelAsync(Kind, _subject, "Accepted.", TestContext.Current.CancellationToken)));
        _clock.UtcNow = _clock.UtcNow.AddDays(10);
        await RunDueAsync();

        // Assert
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(0, _handler.Calls);
        Assert.Equal(FollowUpState.Canceled, stored.State);
        Assert.Equal(LeasedWorkItemStatus.Completed, stored.Status);
        Assert.All(stored.Steps, step => Assert.Equal(FollowUpStepStatus.Canceled, step.Status));
    }

    [Fact]
    public async Task PausedWhileAStepIsSent_KeepsTheStepSent_AndNeverSendsItAgainAfterResuming()
    {
        // Arrange
        var followUp = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        _handler.WhileSending = async () => Assert.Equal(1, await WithServiceAsync(service => service.PauseAsync(Kind, _subject, "On hold.", TestContext.Current.CancellationToken)));

        // Act: someone pauses the follow-up while its handler sends the first step.
        await RunDueAsync();

        // Assert: the pause holds, and the step that went out is recorded as sent.
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(1, _handler.Sent);
        Assert.Equal(FollowUpState.Paused, stored.State);
        Assert.Equal("On hold.", stored.StateReason);
        Assert.Equal([FollowUpStepStatus.Sent, FollowUpStepStatus.Scheduled], stored.Steps.Select(step => step.Status));

        // Act: it is resumed, and the queue runs until just before the second step is due.
        _clock.UtcNow = _clock.UtcNow.AddHours(1);
        Assert.Equal(1, await WithServiceAsync(service => service.ResumeAsync(Kind, _subject, TestContext.Current.CancellationToken)));
        await RunDueAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(1);
        await RunDueAsync();

        // Assert
        Assert.Equal(1, _handler.Sent);

        // Act: the second step.
        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        await RunDueAsync();

        // Assert
        stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(2, _handler.Sent);
        Assert.Equal(FollowUpState.Completed, stored.State);
    }

    [Fact]
    public async Task CanceledWhileAStepIsSent_KeepsTheStepSent_AndTheCancellation()
    {
        // Arrange
        var followUp = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        _handler.WhileSending = async () => Assert.Equal(1, await WithServiceAsync(service => service.CancelAsync(Kind, _subject, "Accepted.", TestContext.Current.CancellationToken)));

        // Act
        await RunDueAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(10);
        await RunDueAsync();

        // Assert
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(1, _handler.Sent);
        Assert.Equal(FollowUpState.Canceled, stored.State);
        Assert.Equal("Accepted.", stored.StateReason);
        Assert.Equal([FollowUpStepStatus.Sent, FollowUpStepStatus.Canceled], stored.Steps.Select(step => step.Status));
    }

    [Fact]
    public async Task PausedWhileTheLastStepIsSent_CompletesTheFollowUp()
    {
        // Arrange
        var followUp = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        await RunDueAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(3);
        _handler.WhileSending = () => WithServiceAsync(service => service.PauseAsync(Kind, _subject, cancellationToken: TestContext.Current.CancellationToken));

        // Act
        await RunDueAsync();

        // Assert: nothing is left to hold.
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(2, _handler.Sent);
        Assert.Equal(FollowUpState.Completed, stored.State);
        Assert.Null(stored.PausedUtc);
        Assert.NotNull(stored.ClosedUtc);
    }

    [Fact]
    public async Task PausedAndResumedWhileAStepIsSent_SendsTheStepOnce()
    {
        // Arrange
        var followUp = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        _handler.WhileSending = async () =>
        {
            await WithServiceAsync(service => service.PauseAsync(Kind, _subject, cancellationToken: TestContext.Current.CancellationToken));
            await WithServiceAsync(service => service.ResumeAsync(Kind, _subject, TestContext.Current.CancellationToken));

            // Another node looks at the queue while the step is still on its way.
            Assert.Equal(0, await RunDueAsync());
        };

        // Act
        await RunDueAsync();
        _clock.UtcNow = _clock.UtcNow.AddHours(1);
        await RunDueAsync();

        // Assert: the follow-up waits for its second step.
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(1, _handler.Calls);
        Assert.Equal(FollowUpState.Active, stored.State);
        Assert.Equal([FollowUpStepStatus.Sent, FollowUpStepStatus.Scheduled], stored.Steps.Select(step => step.Status));
        Assert.Equal(LeasedWorkItemStatus.Pending, stored.Status);
        Assert.Equal(stored.Steps[1].DueUtc, stored.NextAttemptUtc);
    }

    [Fact]
    public async Task RunDue_GivesUpOnAStep_WhenEveryTryFails_AndStillSendsTheNext()
    {
        // Arrange
        var followUp = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        _handler.Failures = 10;

        // Act: ten tries fail.
        for (var attempt = 0; attempt < 10; attempt++)
        {
            await RunDueAsync();
            _clock.UtcNow = (await LoadAsync(followUp.ItemId)).NextAttemptUtc;
        }

        // Assert
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(10, _handler.Calls);
        Assert.Equal([FollowUpStepStatus.Failed, FollowUpStepStatus.Scheduled], stored.Steps.Select(step => step.Status));
        Assert.Equal(FollowUpState.Active, stored.State);
        Assert.Equal(LeasedWorkItemStatus.Pending, stored.Status);
        Assert.Equal(0, stored.AttemptCount);
        Assert.Equal([FollowUpChangeKind.Scheduled, FollowUpChangeKind.StepFailed], _observer.Changes);

        // Act: the clock is at the second step now.
        Assert.Equal(stored.Steps[1].DueUtc, _clock.UtcNow);
        await RunDueAsync();

        // Assert
        stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(1, _handler.Sent);
        Assert.Equal([FollowUpStepStatus.Failed, FollowUpStepStatus.Sent], stored.Steps.Select(step => step.Status));
        Assert.Equal(FollowUpState.Completed, stored.State);
    }

    [Fact]
    public async Task RunDue_TellsEveryObserverOnce_AndSendsNothingAgain_WhenOneFails()
    {
        // Arrange: the first of the two observers throws on every change of the queue.
        var followUp = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(2);

        // Act
        await RunDueAsync();
        _clock.UtcNow = _clock.UtcNow.AddHours(1);
        await RunDueAsync();

        // Assert
        Assert.Equal(1, _handler.Calls);
        Assert.Equal([FollowUpChangeKind.Scheduled, FollowUpChangeKind.StepDue], _observer.Changes);
        Assert.Equal(FollowUpStepStatus.Sent, (await LoadAsync(followUp.ItemId)).Steps[0].Status);
    }

    [Fact]
    public async Task RunDue_ForAKindWithoutAHandler_IsSentByTheObservers_AndTriedAgainWhenTheyFail()
    {
        // Arrange
        await using var scope = _provider.CreateAsyncScope();
        var followUp = await scope.ServiceProvider.GetRequiredService<IFollowUpService>()
            .ScheduleAsync(ObservedKind, _subject, _clock.UtcNow, cancellationToken: TestContext.Current.CancellationToken);
        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        _observer.Failures = 1;

        // Act: the observer that sends the step fails.
        await RunDueAsync();

        // Assert
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(FollowUpStepStatus.Scheduled, stored.Steps[0].Status);
        Assert.Equal(1, stored.AttemptCount);

        // Act: it works the second time.
        _clock.UtcNow = stored.NextAttemptUtc;
        await RunDueAsync();
        await RunDueAsync();

        // Assert: told once, not again after the step was recorded.
        Assert.Equal([FollowUpChangeKind.Scheduled, FollowUpChangeKind.StepDue], _observer.Changes);
        Assert.Equal(FollowUpStepStatus.Sent, (await LoadAsync(followUp.ItemId)).Steps[0].Status);
    }

    [Fact]
    public async Task RunDue_TriesAStepAgain_WhenItsHandlerTimesOut()
    {
        // Arrange: an HTTP client reports a timeout as a canceled task, though nobody canceled the run.
        var followUp = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        _handler.WhileSending = () => throw new TaskCanceledException("The request timed out.");

        // Act
        await RunDueAsync();

        // Assert: the failure counts as an attempt and the follow-up goes back to the queue.
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(FollowUpStepStatus.Scheduled, stored.Steps[0].Status);
        Assert.Equal(1, stored.AttemptCount);
        Assert.Equal(LeasedWorkItemStatus.Pending, stored.Status);
    }

    [Fact]
    public async Task Schedule_Again_ReplacesTheOpenFollowUp()
    {
        // Arrange
        var first = await ScheduleAsync();

        // Act
        var second = await ScheduleAsync();

        // Assert
        Assert.NotEqual(first.ItemId, second.ItemId);
        Assert.Equal(FollowUpState.Canceled, (await LoadAsync(first.ItemId)).State);
        Assert.Equal(FollowUpState.Active, (await LoadAsync(second.ItemId)).State);
    }

    [Fact]
    public async Task Schedule_ReturnsNothing_WhenTheKindIsOff()
    {
        // Arrange
        _kinds.Settings.Enabled = false;

        // Act
        var followUp = await WithServiceAsync(service => service.ScheduleAsync(Kind, _subject, _clock.UtcNow, cancellationToken: TestContext.Current.CancellationToken));

        // Assert
        Assert.Null(followUp);
    }

    [Fact]
    public async Task RunDue_SkipsTheStep_WhenTheKindIsTurnedOffAfterwards()
    {
        // Arrange
        var followUp = await ScheduleAsync();
        _kinds.Settings.Enabled = false;
        _clock.UtcNow = _clock.UtcNow.AddDays(2);

        // Act
        await RunDueAsync();

        // Assert
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(0, _handler.Calls);
        Assert.Equal(FollowUpStepStatus.Skipped, stored.Steps[0].Status);
    }

    private async Task<FollowUp> ScheduleAsync()
    {
        await using var scope = _provider.CreateAsyncScope();

        var followUp = await scope.ServiceProvider.GetRequiredService<IFollowUpService>()
            .ScheduleAsync(Kind, _subject, _clock.UtcNow, cancellationToken: TestContext.Current.CancellationToken);

        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        return followUp;
    }

    private async Task<TResult> WithServiceAsync<TResult>(Func<IFollowUpService, Task<TResult>> action)
    {
        await using var scope = _provider.CreateAsyncScope();

        var result = await action(scope.ServiceProvider.GetRequiredService<IFollowUpService>());

        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        return result;
    }

    private async Task<int> RunDueAsync()
    {
        await using var scope = _provider.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<FollowUpProcessor>().RunDueAsync(TestContext.Current.CancellationToken);
    }

    private async Task<FollowUp> LoadAsync(string itemId)
    {
        await using var session = _store.CreateSession();

        return await session.Query<FollowUp, FollowUpIndex>(index => index.ItemId == itemId, collection: FollowUpsConstants.CollectionName)
            .FirstOrDefaultAsync(TestContext.Current.CancellationToken);
    }

    private sealed class TestKindCatalog : IFollowUpKindCatalog
    {
        private readonly FollowUpKind _kind = new()
        {
            Name = Kind,
            HandlerType = typeof(CountingHandler),
            DefaultOffsets = [TimeSpan.FromDays(2), TimeSpan.FromDays(5)],
        };

        private readonly FollowUpKind _observedKind = new()
        {
            Name = ObservedKind,
            DefaultOffsets = [TimeSpan.FromDays(2), TimeSpan.FromDays(5)],
        };

        public FollowUpKindSettings Settings { get; } = new()
        {
            Enabled = true,
            Offsets = [TimeSpan.FromDays(2), TimeSpan.FromDays(5)],
            SendWindow = new FollowUpSendWindow(),
        };

        public IReadOnlyList<FollowUpKind> List()
            => [_kind, _observedKind];

        public FollowUpKind Find(string name)
            => List().FirstOrDefault(kind => string.Equals(name, kind.Name, StringComparison.OrdinalIgnoreCase));

        public Task<FollowUpKindSettings> GetSettingsAsync(string name, CancellationToken cancellationToken = default)
            => Task.FromResult(Find(name) is null ? null : Settings);
    }

    private sealed class CountingHandler : IFollowUpKindHandler
    {
        public int Calls { get; private set; }

        public int Sent { get; private set; }

        /// <summary>
        /// Gets or sets how many of the next tries fail.
        /// </summary>
        public int Failures { get; set; }

        /// <summary>
        /// Gets or sets what happens while the next step is being sent; it happens once.
        /// </summary>
        public Func<Task> WhileSending { get; set; }

        public async Task<FollowUpStepResult> SendAsync(FollowUpStepContext context, CancellationToken cancellationToken = default)
        {
            Calls++;

            if (Failures > 0)
            {
                Failures--;

                throw new InvalidOperationException("The mail server is down.");
            }

            if (WhileSending is { } whileSending)
            {
                WhileSending = null;

                await whileSending();
            }

            Sent++;

            return FollowUpStepResult.Sent();
        }
    }

    private sealed class RecordingObserver : IFollowUpObserver
    {
        public List<FollowUpChangeKind> Changes { get; } = [];

        /// <summary>
        /// Gets or sets how many of the next changes it fails on.
        /// </summary>
        public int Failures { get; set; }

        public Task OnChangedAsync(FollowUpChange change, CancellationToken cancellationToken = default)
        {
            if (Failures > 0)
            {
                Failures--;

                throw new InvalidOperationException("The workflow could not start.");
            }

            Changes.Add(change.Kind);

            return Task.CompletedTask;
        }
    }

    // Fails on every change of the queue about a kind with a handler.
    private sealed class FailingObserver : IFollowUpObserver
    {
        public Task OnChangedAsync(FollowUpChange change, CancellationToken cancellationToken = default)
            => change.FollowUp.Kind == Kind && change.Kind is FollowUpChangeKind.StepDue or FollowUpChangeKind.StepFailed or FollowUpChangeKind.Completed
                ? throw new InvalidOperationException("The observer is broken.")
                : Task.CompletedTask;
    }

    private sealed class MutableClock : IClock
    {
        // Thursday 15 January 2026, 10:00 in Los Angeles.
        public DateTime UtcNow { get; set; } = new(2026, 1, 15, 18, 0, 0, DateTimeKind.Utc);

        public ITimeZone[] GetTimeZones() => [];

        public ITimeZone GetTimeZone(string timeZoneId) => null;

        public ITimeZone GetSystemTimeZone() => null;

        public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone) => dateTimeOffset;
    }
}
