using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;
using YesSql;
using TestWorkItem = CrestApps.OrchardCore.Tests.Core.WorkQueues.LeasedWorkQueueTests.TestWorkItem;

namespace CrestApps.OrchardCore.Tests.Core.WorkQueues;

/// <summary>
/// A handler that asks for it is told once when its item is completed or given up, after the queue has settled it, and
/// never of a try that waits or is made again.
/// </summary>
public sealed class LeasedWorkRunnerSettledTests : IAsyncLifetime
{
    private const string Collection = "WorkQueueTests";
    private const int MaxAttempts = 2;

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"work-runner-{Guid.NewGuid():N}.db");
    private readonly HandlerState _state = new();
    private DateTime _now = new(2026, 11, 4, 12, 0, 0, DateTimeKind.Utc);
    private IStore _store;
    private ServiceProvider _provider;

    public async ValueTask InitializeAsync()
    {
        _store = await LeasedWorkQueueTests.CreateStoreAsync(_databasePath);

        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(() => _now);

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddSingleton(_store);
        services.AddSingleton(_state);
        services.AddSingleton(clock.Object);
        services.AddScoped(_ => _store.CreateSession());
        services.AddLeasedWorkQueue<TestWorkItem>(options =>
        {
            options.CollectionName = Collection;
            options.MaxAttempts = MaxAttempts;
        });
        services.AddLeasedWorkRunner<TestWorkItem, Handler>();

        _provider = services.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);
    }

    [Fact]
    public async Task ACompletedItem_IsToldOnce_AfterItIsSettled()
    {
        // Arrange
        await EnqueueAsync();
        _state.Handle = () => LeasedWorkOutcome.Done;

        // Act
        var first = await RunDueAsync();
        var second = await RunDueAsync();

        // Assert
        Assert.Equal((1, 0), first);
        Assert.Equal((0, 0), second);
        Assert.Equal([(LeasedWorkItemStatus.Completed, null)], _state.Settled);
        Assert.Equal(LeasedWorkItemStatus.Completed, Assert.Single(_state.StoredWhenTold));
    }

    [Fact]
    public async Task AnItemGivenUp_IsToldWithTheReason()
    {
        // Arrange
        await EnqueueAsync();
        _state.Handle = () => LeasedWorkOutcome.GiveUp("The record is gone.");

        // Act
        await RunDueAsync();

        // Assert
        Assert.Equal([(LeasedWorkItemStatus.DeadLettered, "The record is gone.")], _state.Settled);
        Assert.Equal(LeasedWorkItemStatus.DeadLettered, Assert.Single(_state.StoredWhenTold));
    }

    [Fact]
    public async Task AnItemThatFails_IsToldAfterItsLastAttemptOnly()
    {
        // Arrange
        await EnqueueAsync();
        _state.Handle = () => throw new InvalidOperationException("Down.");

        // Act
        await RunDueAsync();
        var afterTheFirst = _state.Settled.Count;
        _now = _now.AddDays(1);
        await RunDueAsync();

        // Assert
        Assert.Equal(0, afterTheFirst);
        Assert.Equal([(LeasedWorkItemStatus.DeadLettered, "Down.")], _state.Settled);
    }

    [Fact]
    public async Task AnItemThatWaits_IsNotTold()
    {
        // Arrange
        await EnqueueAsync();
        _state.Handle = () => LeasedWorkOutcome.Wait("Not ready.");

        // Act
        await RunDueAsync();

        // Assert
        Assert.Empty(_state.Settled);
    }

    [Fact]
    public async Task AFailureWhileTelling_LeavesTheItemSettled()
    {
        // Arrange
        await EnqueueAsync();
        _state.Handle = () => LeasedWorkOutcome.Done;
        _state.TellFails = true;

        // Act
        var result = await RunDueAsync();

        // Assert
        Assert.Equal((1, 0), result);
        Assert.Equal(LeasedWorkItemStatus.Completed, Assert.Single(_state.StoredWhenTold));
        Assert.Equal((0, 0), await RunDueAsync());
    }

    private async Task EnqueueAsync()
    {
        await using var scope = _provider.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<ILeasedWorkQueue<TestWorkItem>>()
            .EnqueueAsync(new TestWorkItem { ItemId = "work", NextAttemptUtc = _now }, TestContext.Current.CancellationToken);
        await scope.ServiceProvider.GetRequiredService<ISession>().SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<(int Done, int Failed)> RunDueAsync()
    {
        await using var scope = _provider.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<LeasedWorkRunner<TestWorkItem>>().RunDueAsync(TestContext.Current.CancellationToken);
    }

    private sealed class HandlerState
    {
        public Func<LeasedWorkOutcome> Handle { get; set; }

        public bool TellFails { get; set; }

        public List<(LeasedWorkItemStatus Status, string Error)> Settled { get; } = [];

        public List<LeasedWorkItemStatus> StoredWhenTold { get; } = [];
    }

    private sealed class Handler : ILeasedWorkSettledHandler<TestWorkItem>
    {
        private readonly HandlerState _state;
        private readonly ISession _session;

        public Handler(HandlerState state, ISession session)
        {
            _state = state;
            _session = session;
        }

        public Task<LeasedWorkOutcome> HandleAsync(TestWorkItem work, CancellationToken cancellationToken = default)
            => Task.FromResult(_state.Handle());

        public async Task SettledAsync(TestWorkItem work, CancellationToken cancellationToken = default)
        {
            var stored = await _session.Query<TestWorkItem, LeasedWorkItemIndex>(index => index.ItemId == work.ItemId, collection: Collection).FirstOrDefaultAsync(cancellationToken);

            _state.StoredWhenTold.Add(stored.Status);
            _state.Settled.Add((work.Status, work.LastError));

            if (_state.TellFails)
            {
                throw new InvalidOperationException("The observer failed.");
            }
        }
    }
}
