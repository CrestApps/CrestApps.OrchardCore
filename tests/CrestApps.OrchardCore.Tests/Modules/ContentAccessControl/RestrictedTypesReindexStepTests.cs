using CrestApps.OrchardCore.ContentAccessControl;
using CrestApps.OrchardCore.ContentAccessControl.Indexes;
using CrestApps.OrchardCore.ContentAccessControl.Migrations;
using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.Roles.Core.Indexes;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.ContentAccessControl;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Data;
using OrchardCore.Locking;
using OrchardCore.Modules;
using YesSql;
using YesSql.Indexes;
using YesSql.Sql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Modules.ContentAccessControl;

/// <summary>
/// #1800: a type whose restriction changed had its items indexed by a task that ran once, after the request. A site that
/// stopped part way, or an item that failed, left the rest unindexed for good, hidden from the people allowed to see them. It
/// is a resumable step now, asked for with the change.
/// </summary>
public sealed class RestrictedTypesReindexStepTests
{
    private const string Page = "Page";
    private const string Report = "Report";

    private readonly LocalLock _lock = new(NullLogger<LocalLock>.Instance);

    /// <summary>
    /// The feature's own registration: storing the definition asks for the step, so both are saved together.
    /// </summary>
    [Fact]
    public async Task ChangingATypesRestriction_AsksForTheStep_WithTheDefinition()
    {
        // Arrange
        var document = new ResumableStepsDocument();
        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.LoadTypeDefinitionAsync(Page)).ReturnsAsync(ContentAccessRoleIndexTests.TypeDefinition(Page, restricted: false));
        var services = new ServiceCollection();
        services.AddSingleton(definitions.Object);
        services.AddSingleton(CheckoutMigrationTestHelper.Steps(document));
        services.AddSingleton<IClock, Clock>();
        new ContentDefinitionStartup().ConfigureServices(services);
        await using var provider = services.BuildServiceProvider();

        // Act
        await provider.GetRequiredService<IContentDefinitionManager>().StoreTypeDefinitionAsync(ContentAccessRoleIndexTests.TypeDefinition(Page, restricted: true));

        // Assert
        var pending = Assert.Single(document.Pending);
        Assert.Equal(RestrictedTypesReindexStep.StepName, pending.Key);
        Assert.StartsWith(Page + "|", Assert.Single(pending.Value.Data).Key, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheStep_IndexesTheItemsOfEveryChangedType_AndIsThenDone()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync((Page, 150), (Report, 3));
        var document = new ResumableStepsDocument();
        await RequestAsync(document, Page, 1);
        await RequestAsync(document, Report, 2);

        // Act
        var ran = await RunAsync(harness, document);

        // Assert
        Assert.Equal(1, ran);
        Assert.Empty(document.Pending);
        Assert.Equal(153, await CountRowsAsync(harness));
    }

    /// <summary>
    /// A run goes on from the item the last one got to: the items before it aren't saved again.
    /// </summary>
    [Fact]
    public async Task TheStep_GoesOnFromWhereTheLastRunGotTo()
    {
        // Arrange: a run that got to the 100th item and saved its progress.
        await using var harness = await CreateHarnessAsync((Page, 150));
        var hundredth = await DocumentIdAsync(harness, 100);
        var document = new ResumableStepsDocument();
        await RequestAsync(document, Page, 1, new RestrictedTypeChange(new ReindexProgress(hundredth)));

        // Act
        await RunAsync(harness, document);

        // Assert
        Assert.Equal(50, await CountRowsAsync(harness));
        Assert.Empty(document.Pending);
    }

    /// <summary>
    /// Changing the type again while its items are being indexed starts over, or the items done before would keep the rows of
    /// the first change.
    /// </summary>
    [Fact]
    public async Task ChangingTheTypeAgain_WhileTheStepRuns_StartsFromTheFirstItem()
    {
        // Arrange: the second change comes in once the first run read its first item.
        var document = new ResumableStepsDocument();
        var changedAgain = false;
        await using var harness = await CreateHarnessAsync(
            [(Page, 5)],
            services => services.AddScoped<IScopedIndexProvider>(_ => new WatchingIndexProvider(() =>
            {
                if (!changedAgain)
                {
                    changedAgain = true;
                    RequestAsync(document, Page, 2).GetAwaiter().GetResult();
                }
            })));
        await RequestAsync(document, Page, 1);

        // Act
        await RunAsync(harness, document);

        // Assert: the first change is done, the second waits for its first item.
        var pending = Assert.Single(document.Pending[RestrictedTypesReindexStep.StepName].Data);
        Assert.EndsWith("2", pending.Key, StringComparison.Ordinal);
        Assert.Equal("0", pending.Value);
        await RunAsync(harness, document);
        Assert.Empty(document.Pending);
    }

    /// <summary>
    /// A type whose items all fail is tried again on the next run; the others are done.
    /// </summary>
    [Fact]
    public async Task ATypeThatFails_KeepsNoOtherTypeWaiting()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync([(Page, 20), (Report, 3)], services => services
            .AddScoped<IScopedIndexProvider>(_ => new FailingIndexProvider(Page)));
        var document = new ResumableStepsDocument();
        await RequestAsync(document, Page, 1);
        await RequestAsync(document, Report, 2);

        // Act
        await RunAsync(harness, document);

        // Assert
        var pending = Assert.Single(document.Pending[RestrictedTypesReindexStep.StepName].Data);
        Assert.StartsWith(Page + "|", pending.Key, StringComparison.Ordinal);
        Assert.Equal("0|1", pending.Value);
        Assert.Equal(3, await CountRowsAsync(harness));
    }

    /// <summary>
    /// A run that has no time left stops with a type that has more items, and the next one starts with the other types.
    /// </summary>
    [Fact]
    public async Task ATypeWithManyItems_KeepsNoOtherTypeWaiting()
    {
        // Arrange: a run without time indexes 500 items, so the pages take three.
        await using var harness = await CreateHarnessAsync((Page, 1_001), (Report, 3));
        var document = new ResumableStepsDocument();
        await RequestAsync(document, Page, 1);
        await RequestAsync(document, Report, 2);

        // Act
        await RunAsync(harness, document, maxDuration: TimeSpan.Zero);
        var first = (await CountRowsAsync(harness, Page), await CountRowsAsync(harness, Report));
        await RunAsync(harness, document, maxDuration: TimeSpan.Zero);
        var second = (await CountRowsAsync(harness, Page), await CountRowsAsync(harness, Report));
        await RunAsync(harness, document, maxDuration: TimeSpan.Zero);

        // Assert
        Assert.Equal((500, 0), first);
        Assert.Equal((1_000, 3), second);
        Assert.Equal(1_001, await CountRowsAsync(harness, Page));
        Assert.Empty(document.Pending);
    }

    /// <summary>
    /// Two requests that change a type may index its items at the same time, one of them for the restriction before.
    /// </summary>
    /// <param name="other">How far the other change is.</param>
    [Theory]
    [InlineData("done")]
    [InlineData("1000000")]
    public async Task TwoChangesOfAType_IndexEveryItemAgain(string other)
    {
        // Arrange
        await using var harness = await CreateHarnessAsync((Page, 5));
        var document = new ResumableStepsDocument();
        await RequestAsync(document, Page, 1);
        await RequestAsync(document, Page, 2);
        document.Pending[RestrictedTypesReindexStep.StepName].Data[Page + "|1"] = other;
        document.Pending[RestrictedTypesReindexStep.StepName].Data[Page + "|2"] = "done";

        // Act
        await RunAsync(harness, document);

        // Assert
        Assert.Equal(5, await CountRowsAsync(harness));
        Assert.Empty(document.Pending);
    }

    /// <summary>
    /// The request that changed the type indexes its items itself, and the background task only goes on when it stopped.
    /// </summary>
    [Fact]
    public async Task AChangeARequestWorksOn_IsTakenOver_OnlyWhenTheRequestStopped()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync((Page, 150));
        var hundredth = await DocumentIdAsync(harness, 100);
        var document = new ResumableStepsDocument();
        var nowUtc = new DateTime(2026, 11, 2, 9, 0, 0, DateTimeKind.Utc);
        await RequestAsync(document, Page, 1, new RestrictedTypeChange(new ReindexProgress(hundredth), nowUtc));

        // Act
        await RunAsync(harness, document, nowUtc.AddSeconds(90));
        var early = await CountRowsAsync(harness);
        await RunAsync(harness, document, nowUtc.AddSeconds(150));

        // Assert: it goes on from the item the request got to.
        Assert.Equal(0, early);
        Assert.Equal(50, await CountRowsAsync(harness));
        Assert.Empty(document.Pending);
    }

    /// <summary>
    /// A request that indexes the type at that moment, for a change this run doesn't know of yet, keeps the type to itself.
    /// </summary>
    [Fact]
    public async Task ATypeSomethingElseIsIndexing_WaitsForTheNextRun()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync((Page, 5), (Report, 3));
        var document = new ResumableStepsDocument();
        await RequestAsync(document, Page, 1);
        await RequestAsync(document, Report, 2);
        var held = await _lock.AcquireLockAsync(RestrictedTypesReindexStep.StepName + "|" + Page);

        // Act
        await RunAsync(harness, document);
        var whileHeld = await CountRowsAsync(harness);
        await held.DisposeAsync();
        await RunAsync(harness, document);

        // Assert
        Assert.Equal(3, whileHeld);
        Assert.Equal(8, await CountRowsAsync(harness));
        Assert.Empty(document.Pending);
    }

    /// <summary>
    /// The request that indexes the type writes only how far its own change is, so the other change has to stay.
    /// </summary>
    [Fact]
    public async Task TwoChangesOfAType_AreBothKept_WhileSomethingElseIndexesIt()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync((Page, 5));
        var document = new ResumableStepsDocument();
        await RequestAsync(document, Page, 1, new RestrictedTypeChange(new ReindexProgress(LastId: 3)));
        await RequestAsync(document, Page, 2);
        var asked = document.Pending[RestrictedTypesReindexStep.StepName].Data.ToDictionary();
        var held = await _lock.AcquireLockAsync(RestrictedTypesReindexStep.StepName + "|" + Page);

        // Act
        await RunAsync(harness, document);
        var whileHeld = document.Pending[RestrictedTypesReindexStep.StepName].Data.ToDictionary();
        await held.DisposeAsync();
        await RunAsync(harness, document);

        // Assert
        Assert.Equal(asked, whileHeld);
        Assert.Equal(5, await CountRowsAsync(harness));
        Assert.Empty(document.Pending);
    }

    [Fact]
    public async Task AChangeARequestIsDoneWith_IsDropped()
    {
        // Arrange
        await using var harness = await CreateHarnessAsync((Page, 5));
        var document = new ResumableStepsDocument();
        await RequestAsync(document, Page, 1);
        document.Pending[RestrictedTypesReindexStep.StepName].Data[Page + "|1"] = "done";

        // Act
        await RunAsync(harness, document);

        // Assert
        Assert.Equal(0, await CountRowsAsync(harness));
        Assert.Empty(document.Pending);
    }

    [Theory]
    [InlineData("0", 0, 0, null, false)]
    [InlineData("120|2", 120, 2, null, false)]
    [InlineData("120|1@638000000000000000", 120, 1, 638000000000000000, false)]
    [InlineData("done", 0, 0, null, true)]
    public void RestrictedTypeChange_IsKeptAsText(string text, long lastId, int failedRuns, long? inHandTicks, bool isDone)
    {
        // Act
        var change = RestrictedTypeChange.Parse(text);

        // Assert
        Assert.Equal(new RestrictedTypeChange(new ReindexProgress(lastId, failedRuns), inHandTicks is { } ticks ? new DateTime(ticks, DateTimeKind.Utc) : null, isDone), change);
        Assert.Equal(text, change.ToString());
    }

    private static Task RequestAsync(ResumableStepsDocument document, string contentType, int id, RestrictedTypeChange change = default)
        => RestrictedTypesReindexStep.RequestAsync(CheckoutMigrationTestHelper.Steps(document), $"{contentType}|{id}", change);

    private static Task<long> DocumentIdAsync(CalendarTestHarness harness, int position)
        => harness.RunAsync(
            async services => (await services.GetRequiredService<ISession>().QueryIndex<ContentItemIndex>().ListAsync(TestContext.Current.CancellationToken)).Select(row => row.DocumentId).Order().ElementAt(position - 1),
            commit: false);

    // One run of the background task's work.
    private Task<int> RunAsync(CalendarTestHarness harness, ResumableStepsDocument document, DateTime? nowUtc = null, TimeSpan? maxDuration = null)
        => harness.RunAsync(
            services => CheckoutMigrationTestHelper.Steps(document).RunPendingAsync(
                [new RestrictedTypesReindexStep(ActivatorUtilities.CreateInstance<RestrictedItemsIndexer>(services), _lock, Mock.Of<IClock>(clock => clock.UtcNow == (nowUtc ?? DateTime.UtcNow)), NullLogger<RestrictedTypesReindexStep>.Instance) { MaxDuration = maxDuration ?? TimeSpan.FromMinutes(1) }],
                NullLogger.Instance,
                TestContext.Current.CancellationToken),
            commit: false);

    private static Task<int> CountRowsAsync(CalendarTestHarness harness)
        => harness.RunAsync(services => services.GetRequiredService<ISession>().QueryIndex<ContentAccessRoleIndex>().CountAsync(TestContext.Current.CancellationToken), commit: false);

    private static Task<int> CountRowsAsync(CalendarTestHarness harness, string contentType)
        => harness.RunAsync(services => services.GetRequiredService<ISession>().QueryIndex<ContentAccessRoleIndex>(row => row.ContentType == contentType).CountAsync(TestContext.Current.CancellationToken), commit: false);

    private static Task<CalendarTestHarness> CreateHarnessAsync(params (string Type, int Count)[] items)
        => CreateHarnessAsync(items, configureServices: null);

    // Published items of restricted types, saved before their roles were indexed.
    private static async Task<CalendarTestHarness> CreateHarnessAsync((string Type, int Count)[] items, Action<IServiceCollection> configureServices)
    {
        var definitions = new Mock<IContentDefinitionManager>();
        definitions.Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>()))
            .ReturnsAsync((string name) => ContentAccessRoleIndexTests.TypeDefinition(name, restricted: true));
        var harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services
                    .AddSingleton(definitions.Object)
                    .AddScoped<IScopedIndexProvider>(provider => new ContentAccessRoleIndexProvider(provider));
                configureServices?.Invoke(services);
            },
            async schema =>
            {
                await ContentAccessControlMigrations.CreateRoleIndexTableAsync(schema);
                await ContentAccessListFilteringTests.CreateContentItemIndexAsync(schema);
                await schema.CreateMapIndexTableAsync<ProbeIndex>(table => table.Column<string>(nameof(ProbeIndex.ContentItemId), column => column.WithLength(26)));
            },
            [new ContentItemIndexProvider()]);

        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            foreach (var (type, count) in items)
            {
                for (var order = 1; order <= count; order++)
                {
                    await session.SaveAsync(ContentAccessListFilteringTests.CreateItem($"{type}{order:000}", type, ["Member"], order));
                }
            }
        });

        return harness;
    }

    private sealed class ProbeIndex : MapIndex
    {
        public string ContentItemId { get; set; }
    }

    private sealed class WatchingIndexProvider : IndexProvider<ContentItem>, IScopedIndexProvider
    {
        private readonly Action _mapped;

        public WatchingIndexProvider(Action mapped)
        {
            _mapped = mapped;
        }

        public override void Describe(DescribeContext<ContentItem> context)
            => context.For<ProbeIndex>().Map(item =>
            {
                _mapped();

                return new ProbeIndex { ContentItemId = item.ContentItemId };
            });
    }

    private sealed class FailingIndexProvider : IndexProvider<ContentItem>, IScopedIndexProvider
    {
        private readonly string _contentType;

        public FailingIndexProvider(string contentType)
        {
            _contentType = contentType;
        }

        public override void Describe(DescribeContext<ContentItem> context)
            => context.For<ProbeIndex>()
                .When(item => item.ContentType == _contentType)
                .Map(ProbeIndex (item) => throw new InvalidOperationException($"'{item.ContentItemId}' has a value the index can't hold."));
    }
}
