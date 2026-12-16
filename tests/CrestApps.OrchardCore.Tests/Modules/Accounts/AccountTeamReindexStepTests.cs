using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Indexes;
using CrestApps.OrchardCore.Accounts.Migrations;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Modules.Accounts;

/// <summary>
/// The account team index of a site upgraded to it (review 4939674082): the migration asks for the resumable reindex
/// step rather than a deferred task (which never runs while a tenant starts), and the step fills the index of the
/// accounts saved before it existed, a batch at a time, from where it stopped.
/// </summary>
public sealed class AccountTeamReindexStepTests
{
    [Fact]
    public async Task Upgrade_AsksForTheStep_AndTheStepIndexesTheAccountsSavedBefore()
    {
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-account-team-step-{Guid.NewGuid():N}.db");
        var documents = new InMemoryDocumentManager<ResumableStepsDocument>();
        var definitions = new InMemoryContentDefinitionManager();
        IStore store = null;

        try
        {
            // Arrange: a site whose accounts were saved before the account team index existed.
            await definitions.AlterTypeDefinitionAsync("Account", type => type.WithPart(nameof(AccountPart)).WithPart(AccountsConstants.ContentParts.Team));
            store = await CreateStoreAsync(path, withTeamIndex: false);

            await using (var session = store.CreateSession())
            {
                for (var i = 0; i < 205; i++)
                {
                    await session.SaveAsync(Account($"account-{i:000}", owner: "staff-1", team: i % 2 == 0 ? ["staff-2"] : []), cancellationToken: TestContext.Current.CancellationToken);
                }

                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            store.Dispose();
            store = await CreateStoreAsync(path, withTeamIndex: true);

            // Act 1: the upgrade, at tenant start.
            await using (var session = store.CreateSession())
            {
                var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);

                await new AccountTeamMigrations(definitions, new ResumableSteps(documents))
                {
                    SchemaBuilder = new SchemaBuilder(store.Configuration, transaction),
                }.UpdateFrom2Async();
                await transaction.CommitAsync(TestContext.Current.CancellationToken);
            }

            var before = await CountRowsAsync(store);

            // Act 2: the background task runs a batch of the step a run, keeping its cursor.
            var context = (await documents.GetOrCreateImmutableAsync()).Pending.GetValueOrDefault(AccountTeamReindexStep.StepName);
            var runs = 0;

            Assert.NotNull(context);

            while (runs++ < 10)
            {
                await using var session = store.CreateSession();

                var done = await new AccountTeamReindexStep(session, definitions).RunAsync(context, TestContext.Current.CancellationToken);

                await session.SaveChangesAsync(TestContext.Current.CancellationToken);

                if (done)
                {
                    break;
                }
            }

            // Assert: nothing was indexed before the step; after it, the owner of every account and the team of every
            // other one, over two runs.
            Assert.Equal(0, before);
            Assert.Equal(2, runs);
            Assert.Equal(205 + 103, await CountRowsAsync(store));

            await using (var session = store.CreateSession())
            {
                Assert.Equal(103, await session.QueryIndex<AccountTeamIndex>(index => index.StaffMemberId == "staff-2").CountAsync(TestContext.Current.CancellationToken));
            }
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }

    [Fact]
    public async Task NewSite_AsksForTheStepToo()
    {
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-account-team-new-{Guid.NewGuid():N}.db");
        var documents = new InMemoryDocumentManager<ResumableStepsDocument>();
        var store = await CreateStoreAsync(path, withTeamIndex: true, createTeamTable: false);

        try
        {
            await using (var session = store.CreateSession())
            {
                var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);

                Assert.Equal(3, await new AccountTeamMigrations(new InMemoryContentDefinitionManager(), new ResumableSteps(documents))
                {
                    SchemaBuilder = new SchemaBuilder(store.Configuration, transaction),
                }.CreateAsync());
                await transaction.CommitAsync(TestContext.Current.CancellationToken);
            }

            Assert.True(await new ResumableSteps(documents).IsPendingAsync(AccountTeamReindexStep.StepName));
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }

    private static async Task<int> CountRowsAsync(IStore store)
    {
        await using var session = store.CreateSession();

        return await session.QueryIndex<AccountTeamIndex>().CountAsync(TestContext.Current.CancellationToken);
    }

    private static ContentItem Account(string id, string owner, string[] team)
    {
        var contentItem = new ContentItem
        {
            ContentItemId = id,
            ContentItemVersionId = id + "-v1",
            ContentType = "Account",
            Published = true,
            Latest = true,
        };

        contentItem.Weld<AccountPart>();
        contentItem.Apply(new AccountTeamPart { OwnerStaffId = owner, TeamStaffIds = [.. team, owner] });

        return contentItem;
    }

    private static async Task<IStore> CreateStoreAsync(string databasePath, bool withTeamIndex, bool createTeamTable = true)
    {
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={databasePath};Pooling=False"));

        store.RegisterIndexes(withTeamIndex ? [new ContentItemIndexProvider(), new AccountTeamIndexProvider()] : [new ContentItemIndexProvider()]);
        await store.InitializeAsync(TestContext.Current.CancellationToken);

        if (withTeamIndex)
        {
            return store;
        }

        await using var session = store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var schemaBuilder = new SchemaBuilder(store.Configuration, transaction);

        await schemaBuilder.CreateMapIndexTableAsync<ContentItemIndex>(table => table
            .Column<string>("ContentItemId", column => column.WithLength(26))
            .Column<string>("ContentItemVersionId", column => column.WithLength(26))
            .Column<bool>("Published")
            .Column<bool>("Latest")
            .Column<string>("ContentType", column => column.WithLength(255))
            .Column<DateTime>("ModifiedUtc")
            .Column<DateTime>("PublishedUtc")
            .Column<DateTime>("CreatedUtc")
            .Column<string>("Owner", column => column.WithLength(255))
            .Column<string>("Author", column => column.WithLength(255))
            .Column<string>("DisplayText", column => column.WithLength(255)));

        // The index table exists (version 1 made it); no index provider wrote its rows yet.
        if (createTeamTable)
        {
            await schemaBuilder.CreateMapIndexTableAsync<AccountTeamIndex>(table => table
                .Column<string>("AccountContentItemId", column => column.WithLength(26))
                .Column<string>("StaffMemberId", column => column.WithLength(26))
                .Column<bool>("Owner")
                .Column<bool>("Published")
                .Column<bool>("Latest"));
        }

        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        return store;
    }
}
