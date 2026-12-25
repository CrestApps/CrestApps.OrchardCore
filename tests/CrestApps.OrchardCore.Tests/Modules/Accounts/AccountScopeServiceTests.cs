using CrestApps.OrchardCore.Accounts.Indexes;
using CrestApps.OrchardCore.Accounts.Migrations;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Moq;
using OrchardCore.ContentManagement;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Modules.Accounts;

/// <summary>
/// "My accounts" (plan 16.2, PSA lane hardening-2): the published accounts whose account team names the user's staff
/// record as the owner (account manager) or one of the team, found through the account team index.
/// </summary>
public sealed class AccountScopeServiceTests
{
    [Fact]
    public async Task GetAccountIdsAsync_ReturnsThePublishedAccountsTheUserLooksAfter()
    {
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-account-scope-{Guid.NewGuid():N}.db");
        var store = await CreateStoreAsync(path);

        try
        {
            await using (var session = store.CreateSession())
            {
                await session.SaveAsync(Account("account-owned", published: true, owner: "staff-1", team: ["staff-2"]), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(Account("account-team", published: true, owner: "staff-2", team: ["staff-1", "staff-1"]), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(Account("account-other", published: true, owner: "staff-2", team: []), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveAsync(Account("account-draft", published: false, owner: "staff-1", team: []), cancellationToken: TestContext.Current.CancellationToken);
                await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            }

            await using (var session = store.CreateSession())
            {
                var service = new AccountScopeService(session, Directory());

                // The account the user manages and the one they are on the team of; never another account or a draft.
                Assert.Equal(["account-owned", "account-team"], (await service.GetAccountIdsAsync("user-1", TestContext.Current.CancellationToken)).Order(StringComparer.Ordinal));
                Assert.Equal(["account-other", "account-owned", "account-team"], (await service.GetAccountIdsAsync("user-2", TestContext.Current.CancellationToken)).Order(StringComparer.Ordinal));

                // A user who is no member of staff, and no user, look after nothing.
                Assert.Empty(await service.GetAccountIdsAsync("customer", TestContext.Current.CancellationToken));
                Assert.Empty(await service.GetAccountIdsAsync(null, TestContext.Current.CancellationToken));

                // The duplicate team member and the owner listed again in the team give one row each.
                var rows = await session.QueryIndex<AccountTeamIndex>(index => index.AccountContentItemId == "account-team").ListAsync(TestContext.Current.CancellationToken);

                Assert.Equal(["staff-1:False", "staff-2:True"], rows.Select(row => $"{row.StaffMemberId}:{row.Owner}").Order(StringComparer.Ordinal));
            }
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }

    private static IStaffDirectory Directory()
    {
        var directory = new Mock<IStaffDirectory>();

        directory.Setup(value => value.FindByUserIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string userId, CancellationToken _) => userId switch
            {
                "user-1" => new StaffMember { ItemId = "staff-1", UserId = "user-1" },
                "user-2" => new StaffMember { ItemId = "staff-2", UserId = "user-2" },
                _ => null,
            });

        return directory.Object;
    }

    private static ContentItem Account(string id, bool published, string owner, string[] team)
    {
        var contentItem = new ContentItem
        {
            ContentItemId = id,
            ContentItemVersionId = id + "-v1",
            ContentType = "Account",
            Published = published,
            Latest = true,
        };

        contentItem.Weld<AccountPart>();
        contentItem.Apply(new AccountTeamPart { OwnerStaffId = owner, TeamStaffIds = [.. team, owner] });

        return contentItem;
    }

    private static async Task<IStore> CreateStoreAsync(string databasePath)
    {
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={databasePath};Pooling=False"));
        store.RegisterIndexes([new AccountTeamIndexProvider()]);
        await store.InitializeAsync(TestContext.Current.CancellationToken);

        await using var session = store.CreateSession();
        var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await new AccountTeamMigrations(new InMemoryContentDefinitionManager(), new ResumableSteps(new InMemoryDocumentManager<ResumableStepsDocument>()))
        {
            SchemaBuilder = new SchemaBuilder(store.Configuration, transaction),
        }.CreateAsync();
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        return store;
    }
}
