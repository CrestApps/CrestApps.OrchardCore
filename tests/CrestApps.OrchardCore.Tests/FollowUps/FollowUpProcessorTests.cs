using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.FollowUps.Core.Indexes;
using CrestApps.OrchardCore.FollowUps.Core.Models;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Migrations;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Localization;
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
    private readonly InvoiceSource _invoices = new();
    private Func<DateTime, DateTime, IReadOnlyList<TimeWindow>> _openWindows;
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
        _store.RegisterIndexes(new IIndexProvider[] { new FollowUpIndexProvider(), new FollowUpRequestedChangeIndexProvider(), new LeasedWorkItemIndexProvider<FollowUp>(FollowUpsConstants.CollectionName) });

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

        // A schedule no source knows, unless a test says when it is open.
        var openHours = new Mock<IOpenHoursService>();
        openHours
            .Setup(service => service.GetOpenWindowsAsync(It.IsAny<string>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, DateTime from, DateTime to, string _, CancellationToken _) => _openWindows?.Invoke(from, to));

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
        services.AddSingleton(openHours.Object);
        services.AddLocalization();
        services.AddSingleton<IRecordSource>(_invoices);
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
    public async Task RunDue_ForAKindWithoutAHandler_Waits_WhileNoObserverSendsIt()
    {
        // Arrange: the kind's steps are sent by a workflow, and the Workflows feature is off. An observer that only listens
        // is there.
        _observer.Sends = false;
        var followUp = await WithServiceAsync(service => service.ScheduleAsync(ObservedKind, _subject, _clock.UtcNow, cancellationToken: TestContext.Current.CancellationToken));
        _clock.UtcNow = _clock.UtcNow.AddDays(2);

        // Act
        await RunDueAsync();

        // Assert: nothing went out, so the step isn't sent, and waiting uses up no try.
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(FollowUpStepStatus.Scheduled, stored.Steps[0].Status);
        Assert.Equal(0, stored.AttemptCount);
        Assert.False(string.IsNullOrEmpty(stored.LastError));
        Assert.Equal(LeasedWorkItemStatus.Pending, stored.Status);
        Assert.Equal(_clock.UtcNow.AddHours(1), stored.NextAttemptUtc);
        Assert.Equal([FollowUpChangeKind.Scheduled], _observer.Changes);

        // Act: the feature is turned on.
        _observer.Sends = true;
        _clock.UtcNow = stored.NextAttemptUtc;
        await RunDueAsync();

        // Assert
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

    [Fact]
    public async Task RunDue_GivesUpAfterTenTries_WhenTheTriesFallOutsideTheSendWindow()
    {
        // Arrange: office hours, so most of the waits between two tries end while the window is closed.
        _kinds.Settings.SendWindow = new FollowUpSendWindow { From = TimeSpan.FromHours(9), To = TimeSpan.FromHours(17) };
        _kinds.Settings.Offsets = [TimeSpan.FromDays(2), TimeSpan.FromDays(30)];
        var followUp = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        _handler.Failures = 100;

        // Act: the queue runs each time the follow-up is due, for as long as the first step is not settled.
        var stored = await LoadAsync(followUp.ItemId);

        for (var run = 0; run < 60 && stored.Steps[0].Status == FollowUpStepStatus.Scheduled; run++)
        {
            await RunDueAsync();
            stored = await LoadAsync(followUp.ItemId);
            _clock.UtcNow = stored.NextAttemptUtc;
        }

        // Assert
        Assert.Equal(FollowUpStepStatus.Failed, stored.Steps[0].Status);
        Assert.Equal(10, _handler.Calls);
        Assert.Equal(0, stored.AttemptCount);
        Assert.Null(stored.LastError);
        Assert.Equal(stored.Steps[1].DueUtc, stored.NextAttemptUtc);
    }

    [Fact]
    public async Task RunDue_KeepsTheTriesAndTheError_WhileItWaitsForTheSendWindow()
    {
        // Arrange: the first try fails at 16:58, so the next one falls after the window closes at 17:00.
        _kinds.Settings.SendWindow = new FollowUpSendWindow { From = TimeSpan.FromHours(9), To = TimeSpan.FromHours(17) };
        var followUp = await ScheduleAsync();
        _clock.UtcNow = new DateTime(2026, 1, 18, 0, 58, 0, DateTimeKind.Utc);
        _handler.Failures = 1;
        await RunDueAsync();
        _clock.UtcNow = (await LoadAsync(followUp.ItemId)).NextAttemptUtc;

        // Act
        await RunDueAsync();

        // Assert
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(1, _handler.Calls);
        Assert.Equal(1, stored.AttemptCount);
        Assert.False(string.IsNullOrEmpty(stored.LastError));
        Assert.Equal(new DateTime(2026, 1, 18, 17, 0, 0, DateTimeKind.Utc), stored.NextAttemptUtc);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0, true)]
    [InlineData(5, false)]
    [InlineData(5, true)]
    [InlineData(1500, false)]
    [InlineData(1500, true)]
    public async Task Schedule_AtTheSameTimeTwice_SendsEachStepOnce(int millisecondsApart, bool firstHasTheHigherId)
    {
        // Arrange: two requests schedule the same kind about the same record, and neither sees the other's follow-up. The
        // stored follow-up keeps whole seconds, and its index the milliseconds until the queue saves it again.
        await using var first = _provider.CreateAsyncScope();
        await using var second = _provider.CreateAsyncScope();
        var one = await first.ServiceProvider.GetRequiredService<IFollowUpService>()
            .ScheduleAsync(Kind, _subject, _clock.UtcNow, cancellationToken: TestContext.Current.CancellationToken);
        _clock.UtcNow = _clock.UtcNow.AddMilliseconds(millisecondsApart);
        var two = await second.ServiceProvider.GetRequiredService<IFollowUpService>()
            .ScheduleAsync(Kind, _subject, _clock.UtcNow, cancellationToken: TestContext.Current.CancellationToken);
        OrderIds(one, two, firstHasTheHigherId);
        await first.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
        await second.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        await RunDueAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(3);
        await RunDueAsync();

        // Assert: the newer one wins, and of two from the same moment the one with the higher id.
        var (winner, loser) = millisecondsApart == 0 && firstHasTheHigherId ? (one, two) : (two, one);
        Assert.Equal(2, _handler.Sent);
        Assert.Equal(FollowUpState.Canceled, (await LoadAsync(loser.ItemId)).State);
        Assert.Equal(FollowUpState.Completed, (await LoadAsync(winner.ItemId)).State);
    }

    [Fact]
    public async Task RunDue_ChecksAgainWithinADay_WhenTheSendWindowNeverOpens()
    {
        // Arrange: the business is open in the morning, the send window in the afternoon.
        _openWindows = MorningsOnly;
        _kinds.Settings.SendWindow = new FollowUpSendWindow { From = TimeSpan.FromHours(13), To = TimeSpan.FromHours(17), HoursScheduleId = "mornings" };
        var followUp = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(2);

        // Act
        await RunDueAsync();

        // Assert
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(0, _handler.Calls);
        Assert.Equal(_clock.UtcNow.AddDays(1), stored.NextAttemptUtc);

        // Act: the settings are corrected.
        _kinds.Settings.SendWindow = new FollowUpSendWindow();
        _clock.UtcNow = stored.NextAttemptUtc;
        await RunDueAsync();

        // Assert
        Assert.Equal(1, _handler.Sent);
    }

    [Fact]
    public async Task RunDue_SendsOnlyTheLatestOverdueStep_AfterAnOutage()
    {
        // Arrange: steps after 2, 5 and 20 days, and a site that is down for a week.
        _kinds.Settings.Offsets = [TimeSpan.FromDays(2), TimeSpan.FromDays(5), TimeSpan.FromDays(20)];
        var followUp = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(7);

        // Act
        await RunDueAsync();
        await RunDueAsync();

        // Assert
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(1, _handler.Sent);
        Assert.Equal([2], _handler.SentSteps);
        Assert.Equal([FollowUpStepStatus.Skipped, FollowUpStepStatus.Sent, FollowUpStepStatus.Scheduled], stored.Steps.Select(step => step.Status));
        Assert.False(string.IsNullOrEmpty(stored.Steps[0].Note));
        Assert.Equal(stored.Steps[2].DueUtc, stored.NextAttemptUtc);
        Assert.Contains(FollowUpChangeKind.StepSkipped, _observer.Changes);
    }

    [Fact]
    public async Task Cancel_FindsTheFollowUp_WhateverTheCaseOfTheKind()
    {
        // Arrange: a database that tells upper from lower case, as PostgreSQL does. YesSql's SQLite columns don't.
        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
            var table = $"\"{FollowUpsConstants.CollectionName}_{nameof(FollowUpIndex)}\"";

            await using var command = transaction.Connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $"ALTER TABLE {table} RENAME COLUMN Kind TO KindBefore; ALTER TABLE {table} ADD COLUMN Kind TEXT COLLATE BINARY";
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        var followUp = await ScheduleAsync();

        // Act
        var canceled = await WithServiceAsync(service => service.CancelAsync(Kind.ToUpperInvariant(), _subject, "Accepted.", TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(1, canceled);
        Assert.Equal(FollowUpState.Canceled, (await LoadAsync(followUp.ItemId)).State);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("schedule")]
    [InlineData("pause")]
    public async Task AChange_NeverFailsTheCallersSave_WhenTheQueueClaimsTheFollowUpInBetween(string change)
    {
        // Arrange: a request signs a proposal, here another follow-up, and changes its follow-up in the same save.
        var cancellationToken = TestContext.Current.CancellationToken;
        var followUp = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        var signed = new RecordRef("Estimate", "signed");

        await using var scope = _provider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IFollowUpService>();
        switch (change)
        {
            case "cancel":
                await service.CancelAsync(Kind, _subject, "Signed.", cancellationToken);
                break;
            case "schedule":
                await service.ScheduleAsync(Kind, _subject, _clock.UtcNow, cancellationToken: cancellationToken);
                break;
            default:
                await service.PauseAsync(Kind, _subject, "On hold.", cancellationToken);
                break;
        }

        var session = scope.ServiceProvider.GetRequiredService<ISession>();
        await session.SaveAsync(new FollowUp { ItemId = "signed", Kind = ObservedKind, Subject = signed, State = FollowUpState.Completed, Status = LeasedWorkItemStatus.Completed }, collection: FollowUpsConstants.CollectionName, cancellationToken: cancellationToken);

        // Act: the queue sends the step before the request saves.
        await RunDueAsync();
        await session.SaveChangesAsync(cancellationToken);
        await RunDueAsync();

        // Assert: the caller's change is saved, the change to the follow-up applies, and the sent step stays sent.
        Assert.NotNull(await LoadAsync("signed"));

        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal(change == "pause" ? FollowUpState.Paused : FollowUpState.Canceled, stored.State);
        Assert.Equal(FollowUpStepStatus.Sent, stored.Steps[0].Status);
        Assert.Equal(1, _handler.Sent);
    }

    [Fact]
    public async Task AChange_IsDropped_WithTheCallersSave()
    {
        // Arrange
        var followUp = await ScheduleAsync();

        // Act: the request that cancels it fails before it saves.
        await using (var scope = _provider.CreateAsyncScope())
        {
            Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<IFollowUpService>().CancelAsync(Kind, _subject, "Signed.", TestContext.Current.CancellationToken));
            await scope.ServiceProvider.GetRequiredService<ISession>().CancelAsync();
        }

        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        await RunDueAsync();

        // Assert
        Assert.Equal(FollowUpState.Active, (await LoadAsync(followUp.ItemId)).State);
        Assert.Equal(1, _handler.Sent);
    }

    [Fact]
    public async Task AChange_IsAppliedOnce_WhenAnotherNodeFindsItAgain()
    {
        // Arrange: paused and resumed.
        var followUp = await ScheduleAsync();
        await WithServiceAsync(service => service.PauseAsync(Kind, _subject, cancellationToken: TestContext.Current.CancellationToken));
        await WithServiceAsync(service => service.ResumeAsync(Kind, _subject, TestContext.Current.CancellationToken));
        var stored = await LoadAsync(followUp.ItemId);

        // Act: a node that read the pause before it was removed applies it after the resume.
        await using (var session = _store.CreateSession())
        {
            await session.SaveAsync(new FollowUpRequestedChange
            {
                ItemId = stored.AppliedChangeIds[0],
                FollowUpId = followUp.ItemId,
                Kind = FollowUpChangeKind.Paused,
                RequestedUtc = _clock.UtcNow,
            }, collection: FollowUpsConstants.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await RunDueAsync();

        // Assert
        Assert.Equal(FollowUpState.Active, (await LoadAsync(followUp.ItemId)).State);
        Assert.Equal([FollowUpChangeKind.Scheduled, FollowUpChangeKind.Paused, FollowUpChangeKind.Resumed], _observer.Changes);
    }

    [Theory]
    [InlineData("Estimate", 247)]
    [InlineData(null, 5)]
    public async Task Schedule_RefusesARecordThatDoesNotFitTheIndex(string recordKind, int idLength)
    {
        // Arrange: 256 characters in all, or a kind of 101.
        var subject = new RecordRef(recordKind ?? new string('k', 101), new string('i', idLength));

        // Act and assert
        await using var scope = _provider.CreateAsyncScope();
        await Assert.ThrowsAsync<ArgumentException>(() => scope.ServiceProvider.GetRequiredService<IFollowUpService>()
            .ScheduleAsync(Kind, subject, _clock.UtcNow, cancellationToken: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Schedule_AtTheSameTimeTwice_SendsOnce_WhenTheNewerOneHasEndedFirst(bool cancelNewer, bool olderHasTheHigherId)
    {
        // Arrange: two requests with the same single step; the newer one is saved, and has ended, before the older one.
        _kinds.Settings.Offsets = [TimeSpan.FromDays(2)];
        var anchorUtc = _clock.UtcNow;
        await using var first = _provider.CreateAsyncScope();
        await using var second = _provider.CreateAsyncScope();
        var older = await first.ServiceProvider.GetRequiredService<IFollowUpService>()
            .ScheduleAsync(Kind, _subject, anchorUtc, cancellationToken: TestContext.Current.CancellationToken);
        _clock.UtcNow = _clock.UtcNow.AddMilliseconds(5);
        var newer = await second.ServiceProvider.GetRequiredService<IFollowUpService>()
            .ScheduleAsync(Kind, _subject, anchorUtc, cancellationToken: TestContext.Current.CancellationToken);
        OrderIds(older, newer, olderHasTheHigherId);
        await second.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        if (cancelNewer)
        {
            _clock.UtcNow = _clock.UtcNow.AddMinutes(1);
            await WithServiceAsync(service => service.CancelAsync(Kind, _subject, "Signed.", TestContext.Current.CancellationToken));
            await first.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
            _clock.UtcNow = anchorUtc.AddDays(2).AddHours(1);
        }
        else
        {
            await first.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
            _clock.UtcNow = anchorUtc.AddDays(2).AddHours(1);
        }

        // Act: both are due at the same time, and the newer one is claimed first.
        await RunDueAsync();
        await RunDueAsync();

        // Assert
        Assert.Equal(cancelNewer ? 0 : 1, _handler.Sent);
        Assert.Equal(cancelNewer ? FollowUpState.Canceled : FollowUpState.Completed, (await LoadAsync(newer.ItemId)).State);

        var stored = await LoadAsync(older.ItemId);
        Assert.Equal(FollowUpState.Canceled, stored.State);
        Assert.Equal("Replaced by a newer follow-up.", stored.StateReason);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Schedule_AtTheSameTimeTwice_SendsOnce_WhenTheNewerOneEndsInTheSameSecond(bool olderHasTheHigherId)
    {
        // Arrange: a single step that is due at once. The newer one is sent before the older one is saved.
        _kinds.Settings.Offsets = [TimeSpan.Zero];
        var anchorUtc = _clock.UtcNow;
        await using var first = _provider.CreateAsyncScope();
        await using var second = _provider.CreateAsyncScope();
        var older = await first.ServiceProvider.GetRequiredService<IFollowUpService>()
            .ScheduleAsync(Kind, _subject, anchorUtc, cancellationToken: TestContext.Current.CancellationToken);
        _clock.UtcNow = _clock.UtcNow.AddMilliseconds(5);
        var newer = await second.ServiceProvider.GetRequiredService<IFollowUpService>()
            .ScheduleAsync(Kind, _subject, anchorUtc, cancellationToken: TestContext.Current.CancellationToken);
        OrderIds(older, newer, olderHasTheHigherId);
        await second.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
        await RunDueAsync();
        Assert.Equal(1, _handler.Sent);
        await first.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        // Act
        await RunDueAsync();

        // Assert
        Assert.Equal(1, _handler.Sent);
        Assert.Equal(FollowUpState.Completed, (await LoadAsync(newer.ItemId)).State);
        Assert.Equal(FollowUpState.Canceled, (await LoadAsync(older.ItemId)).State);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task Schedule_WhileAnotherRequestIsSaved_SendsTheNewOne(int beforeQuery)
    {
        // Arrange: another node, whose clock is ahead, saves its follow-up right before one of the queries of this request.
        _kinds.Settings.Offsets = [TimeSpan.FromDays(2)];
        FollowUp other = null;
        await using var scope = _provider.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<ISession>();
        var intercepted = InterceptedSession.Create(session, beforeQuery, async () =>
        {
            _clock.UtcNow = _clock.UtcNow.AddMinutes(1);
            other = await ScheduleAsync();
            _clock.UtcNow = _clock.UtcNow.AddMinutes(-1);
        });

        // Act
        var followUp = await ActivatorUtilities.CreateInstance<DefaultFollowUpService>(scope.ServiceProvider, intercepted)
            .ScheduleAsync(Kind, _subject, _clock.UtcNow, cancellationToken: TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        _clock.UtcNow = _clock.UtcNow.AddDays(3);
        await RunDueAsync();
        await RunDueAsync();

        // Assert: one of the two is sent, not both and not neither.
        Assert.Equal(1, _handler.Sent);
        Assert.Equal(FollowUpState.Canceled, (await LoadAsync(other.ItemId)).State);
        Assert.Equal(FollowUpState.Completed, (await LoadAsync(followUp.ItemId)).State);
    }

    [Fact]
    public async Task Schedule_Again_OnANodeWhoseClockIsBehind_SendsTheNewOne()
    {
        // Arrange: a node whose clock is ahead scheduled the first one, and another schedules it again.
        _kinds.Settings.Offsets = [TimeSpan.FromDays(2)];
        var earlier = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddMinutes(-3);
        var again = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(3);

        // Act
        await RunDueAsync();

        // Assert
        Assert.Equal(1, _handler.Sent);
        Assert.Equal(FollowUpState.Canceled, (await LoadAsync(earlier.ItemId)).State);
        Assert.Equal(FollowUpState.Completed, (await LoadAsync(again.ItemId)).State);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Schedule_AfterAnEarlierOneEnded_SendsAgain(bool canceled)
    {
        // Arrange: the clock stands still from the end of the first to the start of the second. Several records, since the
        // ids are random and must not matter.
        _kinds.Settings.Offsets = [TimeSpan.FromDays(2)];
        var subjects = Enumerable.Range(1, 8).Select(number => new RecordRef("Estimate", $"again-{number}")).ToList();
        var anchorUtc = _clock.UtcNow.AddDays(-3);

        foreach (var subject in subjects)
        {
            await WithServiceAsync(service => service.ScheduleAsync(Kind, subject, canceled ? _clock.UtcNow : anchorUtc, cancellationToken: TestContext.Current.CancellationToken));

            if (canceled)
            {
                await WithServiceAsync(service => service.CancelAsync(Kind, subject, "Not yet.", TestContext.Current.CancellationToken));
            }
        }

        await RunDueAsync();
        var sentBefore = _handler.Sent;

        // Act
        foreach (var subject in subjects)
        {
            await WithServiceAsync(service => service.ScheduleAsync(Kind, subject, anchorUtc, cancellationToken: TestContext.Current.CancellationToken));
        }

        await RunDueAsync();

        // Assert
        Assert.Equal(canceled ? 0 : subjects.Count, sentBefore);
        Assert.Equal(sentBefore + subjects.Count, _handler.Sent);
    }

    [Fact]
    public async Task RunDue_ClosesAnOverdueStepWithFailedTriesAsFailed_AndKeepsItsError()
    {
        // Arrange: steps after 2, 5 and 20 days; the first one fails, and the site is down until after the second is due.
        _kinds.Settings.Offsets = [TimeSpan.FromDays(2), TimeSpan.FromDays(5), TimeSpan.FromDays(20)];
        var followUp = await ScheduleAsync();
        _clock.UtcNow = _clock.UtcNow.AddDays(2);
        _handler.Failures = 1;
        await RunDueAsync();
        var error = (await LoadAsync(followUp.ItemId)).LastError;
        _clock.UtcNow = _clock.UtcNow.AddDays(4);

        // Act
        await RunDueAsync();

        // Assert
        var stored = await LoadAsync(followUp.ItemId);
        Assert.Equal([FollowUpStepStatus.Failed, FollowUpStepStatus.Sent, FollowUpStepStatus.Scheduled], stored.Steps.Select(step => step.Status));
        Assert.False(string.IsNullOrEmpty(error));
        Assert.Equal(error, stored.Steps[0].Note);
        Assert.Equal(0, stored.AttemptCount);
        Assert.Null(stored.LastError);
        Assert.Equal([FollowUpChangeKind.Scheduled, FollowUpChangeKind.StepFailed, FollowUpChangeKind.StepDue], _observer.Changes);
    }

    [Fact]
    public async Task AChange_IsAnnouncedOnce_WhenItsRequestCannotBeRemoved()
    {
        // Arrange: a cancellation is asked for, and the database is locked when its request is removed.
        var followUp = await ScheduleAsync();

        await using (var scope = _provider.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IFollowUpService>().CancelAsync(Kind, _subject, "Signed.", TestContext.Current.CancellationToken);
            await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var store = new Mock<IStore>();
        store.SetupSequence(value => value.CreateSession(It.IsAny<bool>()))
            .Returns(() => _store.CreateSession())
            .Throws(new InvalidOperationException("The database is locked."));

        await using (var scope = _provider.CreateAsyncScope())
        {
            var changes = ActivatorUtilities.CreateInstance<FollowUpRequestedChanges>(scope.ServiceProvider, store.Object);

            // Act
            await changes.ApplyAsync(cancellationToken: TestContext.Current.CancellationToken);
        }

        // Assert: canceled, and told.
        Assert.Equal(FollowUpState.Canceled, (await LoadAsync(followUp.ItemId)).State);
        Assert.Equal([FollowUpChangeKind.Scheduled, FollowUpChangeKind.Canceled], _observer.Changes);

        // Act: the next run finds the request again.
        await RunDueAsync();

        // Assert: not told again, and the request is gone.
        Assert.Equal([FollowUpChangeKind.Scheduled, FollowUpChangeKind.Canceled], _observer.Changes);

        await using var session = _store.CreateSession();
        Assert.Equal(0, await session.Query<FollowUpRequestedChange, FollowUpRequestedChangeIndex>(collection: FollowUpsConstants.CollectionName).CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task RunDue_CancelsTheFollowUp_WhenItsRecordIsDeleted()
    {
        // Arrange: two invoices, one of them deleted before the first step.
        var kept = await WithServiceAsync(service => service.ScheduleAsync(Kind, new RecordRef(InvoiceSource.RecordKind, "kept"), _clock.UtcNow, cancellationToken: TestContext.Current.CancellationToken));
        var deleted = await WithServiceAsync(service => service.ScheduleAsync(Kind, new RecordRef(InvoiceSource.RecordKind, "deleted"), _clock.UtcNow, cancellationToken: TestContext.Current.CancellationToken));
        _invoices.Deleted.Add("deleted");
        _clock.UtcNow = _clock.UtcNow.AddDays(2);

        // Act
        await RunDueAsync();

        // Assert
        var stored = await LoadAsync(deleted.ItemId);
        Assert.Equal(1, _handler.Calls);
        Assert.Equal(FollowUpStepStatus.Sent, (await LoadAsync(kept.ItemId)).Steps[0].Status);
        Assert.Equal(FollowUpState.Canceled, stored.State);
        Assert.Equal("The record was deleted.", stored.StateReason);
        Assert.Equal(LeasedWorkItemStatus.Completed, stored.Status);
        Assert.Contains(FollowUpChangeKind.Canceled, _observer.Changes);
    }

    private static List<TimeWindow> MorningsOnly(DateTime fromUtc, DateTime toUtc)
    {
        // 8:00 to 12:00 in Los Angeles (UTC-8) every day.
        var windows = new List<TimeWindow>();

        for (var day = fromUtc.Date.AddDays(-1); day < toUtc; day = day.AddDays(1))
        {
            var start = DateTime.SpecifyKind(day.AddHours(16), DateTimeKind.Utc);
            var end = start.AddHours(4);

            if (end > fromUtc && start < toUtc)
            {
                windows.Add(new TimeWindow(start < fromUtc ? fromUtc : start, end > toUtc ? toUtc : end));
            }
        }

        return windows;
    }

    // The ids are random, and settle nothing but a tie. They are set before the follow-ups are saved.
    private static void OrderIds(FollowUp first, FollowUp second, bool firstHasTheHigherId)
    {
        first.ItemId = firstHasTheHigherId ? "id-2" : "id-1";
        second.ItemId = firstHasTheHigherId ? "id-1" : "id-2";
    }

    [Fact]
    public async Task Schedule_RefusesARecipientThatIsTooLong()
    {
        // Arrange
        var request = new FollowUpRequest
        {
            Kind = Kind,
            Subject = _subject,
            AnchorUtc = _clock.UtcNow,
            Recipient = new PartyRef(PartyKinds.User, new string('u', FollowUpsConstants.MaxRecipientLength)),
        };

        // Act and assert
        await Assert.ThrowsAsync<ArgumentException>(() => WithServiceAsync(service => service.ScheduleAsync(request, TestContext.Current.CancellationToken)));
    }

    private Task<FollowUp> ScheduleAsync()
        => WithServiceAsync(service => service.ScheduleAsync(Kind, _subject, _clock.UtcNow, cancellationToken: TestContext.Current.CancellationToken));

    private async Task<TResult> WithServiceAsync<TResult>(Func<IFollowUpService, Task<TResult>> action)
    {
        await using var scope = _provider.CreateAsyncScope();

        var result = await action(scope.ServiceProvider.GetRequiredService<IFollowUpService>());

        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);

        // On a site this runs when the request that asked for a change ends.
        await using var deferred = _provider.CreateAsyncScope();
        await deferred.ServiceProvider.GetRequiredService<FollowUpRequestedChanges>().ApplyAsync(cancellationToken: TestContext.Current.CancellationToken);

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

        public List<int> SentSteps { get; } = [];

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
            SentSteps.Add(context.Step.Number);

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

        /// <summary>
        /// Gets or sets whether it sends the steps of a kind without a handler, or only listens.
        /// </summary>
        public bool Sends { get; set; } = true;

        public bool SendsStepsOf(FollowUpKind kind)
            => Sends;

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

    // The invoices of the site: every id but the deleted ones.
    private sealed class InvoiceSource : IRecordSource
    {
        public const string RecordKind = "Invoice";

        public HashSet<string> Deleted { get; } = new(StringComparer.Ordinal);

        public string Kind => RecordKind;

        public LocalizationSource DisplayName { get; } = LocalizationSource.Create<InvoiceSource>("Invoice");

        public Task<bool> CanSearchAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<IReadOnlyList<RecordSummary>> SearchAsync(RecordSearch search, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RecordSummary>>([]);

        public Task<IReadOnlyDictionary<string, RecordSummary>> GetSummariesAsync(IReadOnlyCollection<string> ids, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyDictionary<string, RecordSummary>>(ids
                .Where(id => !Deleted.Contains(id))
                .ToDictionary(id => id, id => new RecordSummary { Id = id, Title = $"Invoice {id}" }, StringComparer.Ordinal));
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
