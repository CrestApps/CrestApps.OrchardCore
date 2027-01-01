using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.Core;
using CrestApps.OrchardCore.AgenticCommerce.Core.Indexes;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Indexes;
using CrestApps.OrchardCore.AgenticCommerce.Migrations;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.AgenticCommerce.Ucp;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// Issue #1802: the platforms and checkouts saved before the index kept their host and origin were indexed again in a
/// deferred task, which a restart lost for good. The work is two resumable steps now.
/// </summary>
public sealed class AgentIndexStepsTests : IAsyncLifetime
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"crestapps-agentic-steps-{Guid.NewGuid():N}.db");
    private readonly RecordingLogger<AgentPlatformHostsStep> _platformLog = new();
    private readonly RecordingLogger<AgentCheckoutOriginsStep> _checkoutLog = new();
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_path};Pooling=False"));
        _store.RegisterIndexes([new AgentPlatformIndexProvider(), new AgentCheckoutIndexProvider()], AgenticCommerceStorage.CollectionName);
        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(AgenticCommerceStorage.CollectionName, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);

            await new AgenticCommerceMigrations(steps: null) { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();
            await transaction.CommitAsync(cancellationToken);
        }

        // Five of each, indexed as the version before the columns did.
        await using (var session = _store.CreateSession())
        {
            for (var number = 1; number <= 5; number++)
            {
                var checkout = new AgentCheckout
                {
                    ItemId = $"c{number}",
                    PlatformId = UcpProfileClient.GetUnregisteredPlatformId(ProfileUrl(number)),
                    Protocol = AgenticCommerceConstants.Protocols.Ucp,
                    Status = AgentCheckoutStatus.Incomplete,
                };

                checkout.SetProperty(AgentCheckout.ProfileUrlProperty, ProfileUrl(number));
                await new AgentCheckoutStore(session).CreateAsync(checkout, cancellationToken);
                await new AgentPlatformStore(session).CreateAsync(new AgentPlatform { ItemId = $"p{number}", Name = $"Agent {number}", ProfileUrl = ProfileUrl(number) }, cancellationToken);
            }

            await session.SaveChangesAsync(cancellationToken);
        }

        await ClearHostAsync();
        await ClearOriginAsync();
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _path);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Platforms_ARunStoppedPartWay_GoesOnFromItsCursor()
    {
        // Arrange
        await using var session = _store.CreateSession();
        var document = Pending(AgentPlatformHostsStep.StepName);

        // Act: the site stops after the first pass, whose platforms lose their host again.
        var pending = await ResumableStepKit.PassAsync(document, Platforms(session));
        var afterFirst = await HostsAsync();

        await ClearHostAsync("p1");
        await PassToEndAsync(document, Platforms(session));

        // Assert: the next passes start after them.
        Assert.True(pending);
        Assert.Equal(["p1", "p2"], afterFirst);
        Assert.Equal(["p2", "p3", "p4", "p5"], await HostsAsync());
    }

    [Fact]
    public async Task Platforms_ASecondFullRun_ChangesNothing()
    {
        // Arrange
        await using var session = _store.CreateSession();
        await ResumableStepKit.RunToEndAsync(Platforms(session));
        var before = await SnapshotAsync();

        // Act
        await ResumableStepKit.RunToEndAsync(Platforms(session));

        // Assert
        Assert.Equal(["p1", "p2", "p3", "p4", "p5"], await HostsAsync());
        Assert.Equal(before, await SnapshotAsync());
    }

    [Fact]
    public async Task Platforms_OneThatCannotBeRead_IsSkippedAndLogged()
    {
        // Arrange
        await using var session = _store.CreateSession();
        await ResumableStepKit.CorruptAsync<AgentPlatformIndex>(_store, AgenticCommerceStorage.CollectionName, "p2");

        // Act
        await ResumableStepKit.RunToEndAsync(Platforms(session));

        // Assert
        Assert.Equal(["p1", "p3", "p4", "p5"], await HostsAsync());
        Assert.Contains("p2", Assert.Single(_platformLog.At(LogLevel.Warning)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Checkouts_ARunStoppedPartWay_GoesOnFromItsCursor()
    {
        // Arrange
        await using var session = _store.CreateSession();
        var document = Pending(AgentCheckoutOriginsStep.StepName);

        // Act
        var pending = await ResumableStepKit.PassAsync(document, Checkouts(session));
        var afterFirst = await OriginsAsync();

        await ClearOriginAsync("c1");
        await PassToEndAsync(document, Checkouts(session));

        // Assert
        Assert.True(pending);
        Assert.Equal(["c1", "c2"], afterFirst);
        Assert.Equal(["c2", "c3", "c4", "c5"], await OriginsAsync());
    }

    /// <summary>
    /// An ended checkout never counts toward the share of its origin. Leaving those out keeps the step's work as small as the
    /// allowance, so its first batch is all of it. The open ones count for their origin before it, too.
    /// </summary>
    [Fact]
    public async Task Checkouts_EndedOnesAreLeftAlone_AndNeverCount()
    {
        // Arrange
        await using (var arrange = _store.CreateSession())
        {
            var checkouts = new AgentCheckoutStore(arrange);
            var ended = await checkouts.FindByIdAsync("c2", TestContext.Current.CancellationToken);

            ended.Status = AgentCheckoutStatus.Canceled;
            await checkouts.UpdateAsync(ended, TestContext.Current.CancellationToken);
            await arrange.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await ClearOriginAsync();
        await using var session = _store.CreateSession();

        // Act
        int[] before = [await CountOpenAsync(1), await CountOpenAsync(2)];
        await ResumableStepKit.RunToEndAsync(Checkouts(session));
        int[] after = [await CountOpenAsync(1), await CountOpenAsync(2)];

        // Assert
        Assert.Equal([1, 0], before);
        Assert.Equal([1, 0], after);
        Assert.Equal(["c1", "c3", "c4", "c5"], await OriginsAsync());
    }

    [Fact]
    public async Task Checkouts_ASecondFullRun_ChangesNothing()
    {
        // Arrange
        await using var session = _store.CreateSession();
        await ResumableStepKit.RunToEndAsync(Checkouts(session));
        var before = await SnapshotAsync();

        // Act
        await ResumableStepKit.RunToEndAsync(Checkouts(session));

        // Assert
        Assert.Equal(["c1", "c2", "c3", "c4", "c5"], await OriginsAsync());
        Assert.Equal(before, await SnapshotAsync());
    }

    [Fact]
    public async Task Checkouts_OneThatCannotBeRead_IsSkippedAndLogged()
    {
        // Arrange
        await using var session = _store.CreateSession();
        await ResumableStepKit.CorruptAsync<AgentCheckoutIndex>(_store, AgenticCommerceStorage.CollectionName, "c2");

        // Act
        await ResumableStepKit.RunToEndAsync(Checkouts(session));

        // Assert
        Assert.Equal(["c1", "c3", "c4", "c5"], await OriginsAsync());
        Assert.Contains("c2", Assert.Single(_checkoutLog.At(LogLevel.Warning)), StringComparison.Ordinal);
    }

    private static string ProfileUrl(int number)
        => $"https://agent{number}.example/.well-known/ucp";

    private static ResumableStepsDocument Pending(string name)
        => new() { Pending = { [name] = new ResumableStepContext() } };

    private static async Task PassToEndAsync(ResumableStepsDocument document, IResumableStep step)
    {
        while (await ResumableStepKit.PassAsync(document, step))
        {
        }
    }

    private AgentPlatformHostsStep Platforms(ISession session)
        => new(session, _platformLog) { BatchSize = 2 };

    private AgentCheckoutOriginsStep Checkouts(ISession session)
        => new(session, _checkoutLog) { BatchSize = 2 };

    private Task ClearHostAsync(string itemId = null)
        => ResumableStepKit.ClearAsync<AgentPlatformIndex>(_store, AgenticCommerceStorage.CollectionName, nameof(AgentPlatformIndex.ProfileHost), itemId);

    private Task ClearOriginAsync(string itemId = null)
        => ResumableStepKit.ClearAsync<AgentCheckoutIndex>(_store, AgenticCommerceStorage.CollectionName, nameof(AgentCheckoutIndex.PlatformOrigin), itemId);

    private Task<IReadOnlyList<string>> SnapshotAsync()
        => ResumableStepKit.SnapshotAsync(_store, AgenticCommerceStorage.CollectionName);

    private async Task<string[]> HostsAsync()
    {
        await using var session = _store.CreateSession();

        return [.. (await session.QueryIndex<AgentPlatformIndex>(index => index.ProfileHost != null, AgenticCommerceStorage.CollectionName).ListAsync(TestContext.Current.CancellationToken))
            .Select(index => index.ItemId)
            .Order(StringComparer.Ordinal)];
    }

    private async Task<int> CountOpenAsync(int number)
    {
        await using var session = _store.CreateSession();

        return await new AgentCheckoutStore(session).CountOpenFromSameOriginAsync(AgentPlatformAddress.GetOriginKey(ProfileUrl(number)), TestContext.Current.CancellationToken);
    }

    private async Task<string[]> OriginsAsync()
    {
        await using var session = _store.CreateSession();

        return [.. (await session.QueryIndex<AgentCheckoutIndex>(index => index.PlatformOrigin != null, AgenticCommerceStorage.CollectionName).ListAsync(TestContext.Current.CancellationToken))
            .Select(index => index.ItemId)
            .Order(StringComparer.Ordinal)];
    }
}
