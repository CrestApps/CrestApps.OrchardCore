using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Core.Indexes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.Migrations;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using YesSql;
using YesSql.Indexes;
using YesSql.Provider.Sqlite;
using YesSql.Sql;
using Calendar = CrestApps.OrchardCore.Calendars.Models.Calendar;

namespace CrestApps.OrchardCore.Tests.Upgrades;

/// <summary>
/// One batch of a resumable step (<see cref="CatalogIndexBackfill.RunBatchAsync"/>) when the site goes on around it: the
/// database goes away, someone saves the same record, or the site shuts down. The records are calendars in a real SQLite
/// store, whose stores save them with YesSql's version check.
/// </summary>
public sealed class CatalogIndexBackfillBatchTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-backfill-batch-{Guid.NewGuid():N}.db");
    private readonly RecordingLogger<CatalogIndexBackfillBatchTests> _log = new();
    private readonly WhileSavingIndexProvider _whileSaving = new();
    private InterruptibleConnectionFactory _connections;
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration =>
        {
            configuration.UseSqLite($"Data Source={_path};Pooling=False");
            _connections = new InterruptibleConnectionFactory(configuration.ConnectionFactory);
            configuration.ConnectionFactory = _connections;
        });
        _store.RegisterIndexes([new CalendarIndexProvider(), _whileSaving], CalendarsConstants.CollectionName);
        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(CalendarsConstants.CollectionName, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            var schemaBuilder = new SchemaBuilder(_store.Configuration, transaction);

            await CalendarIndexSchema.CreateAsync(schemaBuilder);
            await schemaBuilder.CreateMapIndexTableAsync<WhileSavingIndex>(table => table
                .Column<string>("Name", column => column.WithLength(255)),
                collection: CalendarsConstants.CollectionName);
            await transaction.CommitAsync(cancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            for (var number = 1; number <= 3; number++)
            {
                await session.SaveAsync(new Calendar { ItemId = $"cal-{number}", Name = $"Calendar {number}" }, true, CalendarsConstants.CollectionName, cancellationToken);
            }

            await session.SaveChangesAsync(cancellationToken);
        }
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// When the database goes away, every record would "fail": the batch stops at the first one instead, and the next run
    /// goes on from it.
    /// </summary>
    [Fact]
    public async Task WhenTheDatabaseGoesAway_TheBatchStops_AndTheNextRunVisitsEveryRecord()
    {
        // Arrange
        var context = new ResumableStepContext();
        _whileSaving.Arm("cal-2", () =>
        {
            _connections.Down = true;

            throw new InvalidOperationException("The connection was lost.");
        });

        // Act
        var stopped = !await RunAsync(context);
        var cursor = context.Cursor;
        await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(context));

        _connections.Down = false;

        var done = await RunAsync(context);

        // Assert
        Assert.True(stopped);
        Assert.Equal("cal-1", cursor);
        Assert.True(done);
        Assert.Equal(["Upgraded", "Upgraded", "Upgraded"], (await ReadAsync()).Select(calendar => calendar.Description));
    }

    /// <summary>
    /// A save can fail because of the moment (a lock, a failover) and not because of the record, so one failure never
    /// leaves a record out: the next run tries it again, and nothing of the failure is kept once it worked.
    /// </summary>
    [Fact]
    public async Task ARecordWhoseSaveFailsOnce_IsTriedAgainOnTheNextRun()
    {
        // Arrange
        var document = Pending();
        _whileSaving.Arm("cal-2", () => throw new TimeoutException("The table is locked."));

        // Act
        var pending = await PassAsync(document);
        var cursor = document.Pending[BatchStep.StepName].Cursor;
        var pendingAfterSecond = await PassAsync(document);

        // Assert
        Assert.True(pending);
        Assert.Equal("cal-1", cursor);
        Assert.False(pendingAfterSecond);
        Assert.Equal(["Upgraded", "Upgraded", "Upgraded"], (await ReadAsync()).Select(calendar => calendar.Description));
        Assert.Contains("cal-2", Assert.Single(_log.At(LogLevel.Warning)), StringComparison.Ordinal);
    }

    /// <summary>
    /// One record that can never be saved must not hold up the records after it for good.
    /// </summary>
    [Fact]
    public async Task ARecordWhoseSaveFailsOnThreeRuns_IsSkippedAndLogged_AndTheOthersAreUpgraded()
    {
        // Arrange
        var document = Pending();
        _whileSaving.Arm("cal-2", () => throw new TimeoutException("The table is locked."), times: int.MaxValue);

        // Act
        bool[] pending = [await PassAsync(document), await PassAsync(document), await PassAsync(document)];

        // Assert
        Assert.Equal([true, true, false], pending);
        Assert.Equal(["Upgraded", null, "Upgraded"], (await ReadAsync()).Select(calendar => calendar.Description));
        Assert.Equal(3, _log.At(LogLevel.Warning).Count());
        Assert.Contains("was skipped", _log.At(LogLevel.Warning).Last(), StringComparison.Ordinal);
    }

    /// <summary>
    /// The step saves the whole record, so a copy it read before someone's save must not be written over that save, and the
    /// record must still be upgraded.
    /// </summary>
    [Fact]
    public async Task ARecordSavedMeanwhile_KeepsThatSave_AndIsStillUpgraded()
    {
        // Arrange
        _whileSaving.Arm("cal-2", () => RenameAsync("cal-2", "Renamed").GetAwaiter().GetResult());

        // Act
        var done = await RunAsync(new ResumableStepContext());

        // Assert
        var calendar = (await ReadAsync())[1];

        Assert.True(done);
        Assert.Equal("Renamed", calendar.Name);
        Assert.Equal("Upgraded", calendar.Description);
        Assert.Empty(_log.At(LogLevel.Warning));
    }

    [Fact]
    public async Task WhenTheSiteShutsDown_TheBatchStops_WithoutSkippingARecord()
    {
        // Arrange
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var context = new ResumableStepContext();
        _whileSaving.Arm("cal-1", shutdown.Cancel);

        // Act
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunAsync(context, shutdown.Token));

        // Assert
        Assert.Null(context.Cursor);
        Assert.Empty(_log.At(LogLevel.Warning));
        Assert.Null((await ReadAsync())[2].Description);
    }

    /// <summary>
    /// The first batch is part of the tenant's activation, which requests wait for, so a batch also ends after a while. It
    /// always visits a record, so the step gets to its end however slow the database is.
    /// </summary>
    [Fact]
    public async Task ABatchThatTakesTooLong_StopsAfterTheRecordItIsAt()
    {
        // Arrange
        var context = new ResumableStepContext();
        var cursors = new List<string>();

        // Act
        for (var run = 0; run < 3; run++)
        {
            Assert.False(await RunAsync(context, maxTime: TimeSpan.Zero));
            cursors.Add(context.Cursor);
        }

        // Assert
        Assert.Equal(["cal-1", "cal-2", "cal-3"], cursors);
        Assert.True(await RunAsync(context, maxTime: TimeSpan.Zero));
    }

    private static ResumableStepsDocument Pending()
        => new() { Pending = { [BatchStep.StepName] = new ResumableStepContext() } };

    private Task<bool> PassAsync(ResumableStepsDocument document)
        => ResumableStepKit.PassAsync(document, new BatchStep(context => RunAsync(context)));

    // Sets the description of every calendar that has none.
    private async Task<bool> RunAsync(ResumableStepContext context, CancellationToken? cancellationToken = null, TimeSpan? maxTime = null)
    {
        await using var session = _store.CreateSession();

        return await CatalogIndexBackfill.RunBatchAsync<Calendar, CalendarIndex>(
            session,
            CalendarsConstants.CollectionName,
            context,
            calendar =>
            {
                if (calendar.Description is not null)
                {
                    return false;
                }

                calendar.Description = "Upgraded";

                return true;
            },
            _log,
            maxTime: maxTime,
            cancellationToken: cancellationToken ?? TestContext.Current.CancellationToken);
    }

    private async Task RenameAsync(string itemId, string name)
    {
        await using var session = _store.CreateSession();
        var calendar = await session.Query<Calendar, CalendarIndex>(index => index.ItemId == itemId, collection: CalendarsConstants.CollectionName).FirstOrDefaultAsync(TestContext.Current.CancellationToken);

        calendar.Name = name;
        await session.SaveAsync(calendar, true, CalendarsConstants.CollectionName, TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<Calendar[]> ReadAsync()
    {
        await using var session = _store.CreateSession();

        return [.. await session.Query<Calendar, CalendarIndex>(collection: CalendarsConstants.CollectionName).OrderBy(index => index.ItemId).ListAsync(TestContext.Current.CancellationToken)];
    }

    private sealed class BatchStep : IResumableStep
    {
        public const string StepName = "Test.Batch";

        private readonly Func<ResumableStepContext, Task<bool>> _run;

        public BatchStep(Func<ResumableStepContext, Task<bool>> run)
        {
            _run = run;
        }

        public string Name => StepName;

        public Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
            => _run(context);
    }

    // An index whose map, once armed, does something the first times a calendar is mapped: YesSql maps a record when it
    // saves the session's changes, after the record was read and before the transaction begins.
    private sealed class WhileSavingIndexProvider : IndexProvider<Calendar>
    {
        private string _itemId;
        private Action _action;
        private int _times;

        public WhileSavingIndexProvider()
        {
            CollectionName = CalendarsConstants.CollectionName;
        }

        public void Arm(string itemId, Action action, int times = 1)
        {
            _itemId = itemId;
            _action = action;
            _times = times;
        }

        public override void Describe(DescribeContext<Calendar> context)
            => context
                .For<WhileSavingIndex>()
                .Map(calendar =>
                {
                    if (_times > 0 && calendar.ItemId == _itemId)
                    {
                        _times--;
                        Task.Run(_action).GetAwaiter().GetResult();
                    }

                    return new WhileSavingIndex { Name = calendar.Name };
                });
    }

    private sealed class WhileSavingIndex : MapIndex
    {
        public string Name { get; set; }
    }
}
