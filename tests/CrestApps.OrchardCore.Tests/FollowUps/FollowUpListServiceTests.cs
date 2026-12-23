using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.FollowUps.Core.Indexes;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Migrations;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using YesSql;
using YesSql.Indexes;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.FollowUps;

/// <summary>
/// The follow-ups list over more follow-ups than it looks at at a time, some of which the reader may not see.
/// </summary>
public sealed class FollowUpListServiceTests : IAsyncLifetime
{
    private const string RecordKind = "Estimate";
    private const int Total = (2 * FollowUpListService.BatchSize) + 50;

    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"follow-ups-list-{Guid.NewGuid():N}.db");
    private IStore _store;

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

        await using var session = _store.CreateSession();
        var transaction = await session.BeginTransactionAsync(cancellationToken);

        await new FollowUpsMigrations { SchemaBuilder = new SchemaBuilder(_store.Configuration, transaction) }.CreateAsync();

        for (var number = 0; number < Total; number++)
        {
            var dueUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMinutes(number);

            await session.SaveAsync(new FollowUp
            {
                ItemId = $"follow-up-{number}",
                Kind = "ProposalFollowUp",
                Subject = new RecordRef(RecordKind, $"{number}"),
                State = FollowUpState.Active,
                CreatedUtc = dueUtc,
                NextAttemptUtc = dueUtc,
                Steps = [new FollowUpStep { Number = 1, DueUtc = dueUtc }],
            }, collection: FollowUpsConstants.CollectionName, cancellationToken: cancellationToken);
        }

        await session.SaveChangesAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task ListPage_CountsAndPagesOnlyWhatTheReaderMaySee_AcrossBatches()
    {
        // Arrange: the reader may see every third record, 350 of the 1,050.
        await using var provider = Provider(id => int.Parse(id, CultureInfo.InvariantCulture) % 3 == 0);
        await using var scope = provider.CreateAsyncScope();
        var list = scope.ServiceProvider.GetRequiredService<FollowUpListService>();
        var query = new FollowUpListQuery { State = FollowUpListQuery.OpenState };
        var expected = Enumerable.Range(0, Total).Where(number => number % 3 == 0).Select(number => $"follow-up-{number}").ToList();
        var listed = new List<string>();

        // Act: page by page, over the end of the first batch (the 167th) and of the second.
        for (var skip = 0; skip < expected.Count; skip += 40)
        {
            var (count, items) = await list.ListPageAsync(query, new ClaimsPrincipal(), skip, 40, TestContext.Current.CancellationToken);

            Assert.Equal(expected.Count, count);
            listed.AddRange(items.Select(followUp => followUp.ItemId));
        }

        // Assert: each once, in the order they are due.
        Assert.Equal(expected, listed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(FollowUpListQuery.OpenState)]
    public async Task ListPage_LeavesOutPausedFollowUps_WhenItAsksWhatIsDue(string state)
    {
        // Arrange: an active and a paused follow-up of one kind, both overdue.
        await using (var session = _store.CreateSession())
        {
            foreach (var followUpState in new[] { FollowUpState.Active, FollowUpState.Paused })
            {
                var dueUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

                await session.SaveAsync(new FollowUp
                {
                    ItemId = $"renewal-{followUpState}",
                    Kind = "RenewalNotice",
                    Subject = new RecordRef(RecordKind, "1"),
                    State = followUpState,
                    CreatedUtc = dueUtc,
                    NextAttemptUtc = dueUtc,
                    Steps = [new FollowUpStep { Number = 1, DueUtc = dueUtc }],
                }, collection: FollowUpsConstants.CollectionName, cancellationToken: TestContext.Current.CancellationToken);
            }

            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var provider = Provider(_ => true);
        await using var scope = provider.CreateAsyncScope();
        var list = scope.ServiceProvider.GetRequiredService<FollowUpListService>();

        // Act
        var (_, open) = await list.ListPageAsync(new FollowUpListQuery { Kind = "RenewalNotice", State = FollowUpListQuery.OpenState }, new ClaimsPrincipal(), 0, 10, TestContext.Current.CancellationToken);
        var (count, due) = await list.ListPageAsync(
            new FollowUpListQuery { Kind = "RenewalNotice", State = state, DueBeforeUtc = new DateTime(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc) }, new ClaimsPrincipal(), 0, 10, TestContext.Current.CancellationToken);

        // Assert: nothing is due while it is paused.
        Assert.Equal(2, open.Count);
        Assert.Equal(1, count);
        Assert.Equal("renewal-Active", Assert.Single(due).ItemId);
    }

    private ServiceProvider Provider(Func<string, bool> maySee)
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        var access = new Mock<ITimelineAccessService>();
        access
            .Setup(service => service.GetVisibleAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<IReadOnlyCollection<RecordRef>>(), TimelineVisibility.Internal, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ClaimsPrincipal _, IReadOnlyCollection<RecordRef> records, TimelineVisibility _, CancellationToken _) => records.Where(record => maySee(record.Id)).ToHashSet());

        var services = new ServiceCollection();

        services.AddLogging();
        services.AddLocalization();
        services.AddScoped(_ => _store.CreateSession());
        services.AddSingleton(authorization.Object);
        services.AddSingleton(access.Object);
        services.AddFollowUpsCore();

        return services.BuildServiceProvider();
    }
}
