using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Indexes;
using CrestApps.OrchardCore.Accounts.Migrations;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Tests.Commerce.B2B;
using CrestApps.OrchardCore.Tests.Utilities;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Security;
using OrchardCore.Users;
using OrchardCore.Users.Models;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Modules.Accounts;

/// <summary>
/// The admins of the published accounts are put in the site role <see cref="AccountMembersOptions.AdministratorRoleName"/>
/// names, through role grants with the account as their source, so Orchard Core's settings for that role (such as
/// requiring two-factor sign-in) reach them. A user leaves the role when no account makes them an admin any more.
/// </summary>
public sealed class AccountAdministratorRolesTests
{
    private const string RoleName = "Account administrator";

    private readonly FakeRoleGrants _grants = new();

    [Fact]
    public async Task AnAdminOfAPublishedAccount_IsPutInTheRole_AndAMemberIsNot()
    {
        await WithStoreAsync(async session =>
        {
            await SaveAsync(session, Account("acme", published: true, ("ada", AccountMemberRole.Admin), ("bob", AccountMemberRole.Member)));

            var roles = Create(session, RoleName);
            await roles.SyncAsync("ada");
            await roles.SyncAsync("bob");

            var grant = Assert.Single(_grants.Grants);
            Assert.Equal(("ada", RoleName, AccountsConstants.AdministratorRoleGrantSource, "acme"), grant);
        });
    }

    [Fact]
    public async Task AnAdminOfADraftAccount_IsNotPutInTheRole()
    {
        await WithStoreAsync(async session =>
        {
            await SaveAsync(session, Account("acme", published: false, ("ada", AccountMemberRole.Admin)));

            await Create(session, RoleName).SyncAsync("ada");

            Assert.Empty(_grants.Grants);
        });
    }

    [Fact]
    public async Task AnAdminWhoBecomesAMember_LosesTheGrant()
    {
        await WithStoreAsync(async session =>
        {
            _grants.Grants.Add(("ada", RoleName, AccountsConstants.AdministratorRoleGrantSource, "acme"));
            await SaveAsync(session, Account("acme", published: true, ("ada", AccountMemberRole.Member)));

            await Create(session, RoleName).SyncAsync("ada");

            Assert.Empty(_grants.Grants);
        });
    }

    [Fact]
    public async Task AGrantFromAnotherSource_IsLeftAlone()
    {
        await WithStoreAsync(async session =>
        {
            _grants.Grants.Add(("ada", RoleName, "Membership", "gold"));

            await Create(session, RoleName).SyncAsync("ada");

            Assert.Equal(("ada", RoleName, "Membership", "gold"), Assert.Single(_grants.Grants));
        });
    }

    [Fact]
    public async Task WithNoRoleConfigured_NobodyIsPutInARole()
    {
        await WithStoreAsync(async session =>
        {
            await SaveAsync(session, Account("acme", published: true, ("ada", AccountMemberRole.Admin)));

            await Create(session, roleName: null).SyncAsync("ada");
            await Create(session, roleName: " ").SyncAsync("ada");

            Assert.Empty(_grants.Grants);
        });
    }

    [Fact]
    public async Task ARoleThatDoesNotExist_IsNotGranted()
    {
        await WithStoreAsync(async session =>
        {
            await SaveAsync(session, Account("acme", published: true, ("ada", AccountMemberRole.Admin)));

            await Create(session, RoleName, roleExists: false).SyncAsync("ada");

            Assert.Empty(_grants.Grants);
        });
    }

    [Fact]
    public async Task AnAdminWhoseRoleWasTakenAwayOnTheUserEditor_IsGrantedItAgain()
    {
        await WithStoreAsync(async session =>
        {
            // The grant is recorded, but the user is no longer in the role.
            _grants.Grants.Add(("ada", RoleName, AccountsConstants.AdministratorRoleGrantSource, "acme"));
            await SaveAsync(session, Account("acme", published: true, ("ada", AccountMemberRole.Admin)));

            await Create(session, RoleName, userInRole: false).SyncAsync("ada");

            Assert.Equal(1, _grants.GrantCalls);
        });
    }

    private AccountAdministratorRoles Create(ISession session, string roleName, bool roleExists = true, bool userInRole = true)
    {
        var roleManager = new Mock<RoleManager<IRole>>(Mock.Of<IRoleStore<IRole>>(), null, null, null, null);
        roleManager.Setup(manager => manager.NormalizeKey(It.IsAny<string>())).Returns((string key) => key?.ToUpperInvariant());
        roleManager.Setup(manager => manager.FindByNameAsync(It.IsAny<string>())).ReturnsAsync(roleExists ? new Role { RoleName = roleName } : null);

        var userManager = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
        userManager.Setup(manager => manager.FindByIdAsync(It.IsAny<string>())).ReturnsAsync((string id) => new User { UserId = id, UserName = id });
        userManager.Setup(manager => manager.IsInRoleAsync(It.IsAny<IUser>(), It.IsAny<string>())).ReturnsAsync(userInRole);

        return new AccountAdministratorRoles(
            session,
            _grants,
            roleManager.Object,
            userManager.Object,
            Options.Create(new AccountMembersOptions { AdministratorRoleName = roleName }),
            NullLogger<AccountAdministratorRoles>.Instance);
    }

    private static ContentItem Account(string id, bool published, params (string UserId, AccountMemberRole Role)[] members)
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
        contentItem.Apply(new AccountMembersPart { Members = [.. members.Select(member => new AccountMember { UserId = member.UserId, UserName = member.UserId, Role = member.Role })] });

        return contentItem;
    }

    private static async Task SaveAsync(ISession session, ContentItem account)
    {
        await session.SaveAsync(account, cancellationToken: TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task WithStoreAsync(Func<ISession, Task> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-account-admin-roles-{Guid.NewGuid():N}.db");
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={path};Pooling=False"));

        try
        {
            store.RegisterIndexes([new AccountMemberIndexProvider()]);
            await store.InitializeAsync(TestContext.Current.CancellationToken);

            await using (var session = store.CreateSession())
            {
                var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
                await new AccountMembersMigrations(new InMemoryContentDefinitionManager())
                {
                    SchemaBuilder = new SchemaBuilder(store.Configuration, transaction),
                }.CreateAsync();
                await transaction.CommitAsync(TestContext.Current.CancellationToken);
            }

            await using (var session = store.CreateSession())
            {
                await test(session);
            }
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }

    private sealed class FakeRoleGrants : IRoleGrantService
    {
        public List<(string UserId, string RoleName, string Source, string SourceId)> Grants { get; } = [];

        public int GrantCalls { get; private set; }

        public Task<bool> GrantAsync(string userId, string roleName, string source, string sourceId)
        {
            GrantCalls++;

            if (!Grants.Contains((userId, roleName, source, sourceId)))
            {
                Grants.Add((userId, roleName, source, sourceId));
            }

            return Task.FromResult(true);
        }

        public Task<bool> RevokeAsync(string userId, string roleName, string source, string sourceId)
            => Task.FromResult(Grants.Remove((userId, roleName, source, sourceId)));

        public Task<IReadOnlyList<RoleGrant>> ListAsync(string userId)
            => Task.FromResult<IReadOnlyList<RoleGrant>>([.. Grants
                .Where(grant => grant.UserId == userId)
                .Select(grant => new RoleGrant { RoleName = grant.RoleName, Source = grant.Source, SourceId = grant.SourceId })]);
    }
}
