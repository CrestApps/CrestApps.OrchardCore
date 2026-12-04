using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.MailingLists.Core;
using CrestApps.OrchardCore.MailingLists.Core.Indexes;
using CrestApps.OrchardCore.MailingLists.Core.Services;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.Tests.Utilities;
using Moq;
using OrchardCore.Modules;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.MailingLists;

/// <summary>
/// The members page's sign-up place filter lists the places most members came from, so a few made-up names can't push
/// the real ones out of it.
/// </summary>
public sealed class MailingListSourceNamesTests : IAsyncLifetime
{
    private readonly string _databasePath = Path.Combine(Path.GetTempPath(), $"mailing-lists-sources-{Guid.NewGuid():N}.db");
    private IStore _store;

    public async ValueTask InitializeAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        _store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={_databasePath};Pooling=False"));
        _store.RegisterIndexes([new MailingListMemberIndexProvider()], MailingListsConstants.CollectionName);

        await _store.InitializeAsync(cancellationToken);
        await _store.InitializeCollectionAsync(MailingListsConstants.CollectionName, cancellationToken);

        await using (var session = _store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(cancellationToken);
            await MailingListsIndexSchema.CreateAsync(new SchemaBuilder(_store.Configuration, transaction));
            await transaction.CommitAsync(cancellationToken);
        }

        await using (var session = _store.CreateSession())
        {
            var members = Store(session);
            var number = 0;

            // Junk names, one member each, sorted before the real ones, then the real places of most members.
            foreach (var sourceName in new[] { "aaa-1", "aaa-2", "aaa-3", "footer", "footer", "footer", "popup", "popup" })
            {
                number++;
                await members.CreateAsync(new MailingListMember
                {
                    ItemId = "member" + number,
                    ListId = "list1",
                    NormalizedEmail = $"person{number}@example.com",
                    Status = MailingListMemberStatus.Subscribed,
                    SourceName = sourceName,
                }, cancellationToken);
            }

            await members.SaveChangesAsync(cancellationToken);
        }
    }

    public ValueTask DisposeAsync()
    {
        TemporarySqliteDatabase.DisposeAndDelete(_store, _databasePath);

        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task TheFilter_ListsThePlacesMostMembersCameFrom_InAlphabeticalOrder()
    {
        // Act
        await using var session = _store.CreateSession();
        var names = await Store(session).ListSourceNamesAsync("list1", 2, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["footer", "popup"], names);
    }

    private static MailingListMemberStore Store(ISession session)
        => new(session, Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc)));
}
