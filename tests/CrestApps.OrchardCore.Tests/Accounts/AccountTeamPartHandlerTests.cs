using System.Security.Claims;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Handlers;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Tests.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Security;
using YesSql;
using YesSql.Provider.Sqlite;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Accounts;

/// <summary>
/// Who looks after an account is security critical, so a signed-in user without <c>ManageAccountTeams</c> who saves an
/// account another way than its editor, such as through the content API or an import, keeps the stored owner and team.
/// </summary>
public sealed class AccountTeamPartHandlerTests
{
    [Fact]
    public async Task WithoutThePermission_ASavedTeamIsKeptAsStored()
    {
        await WithStoreAsync(async store =>
        {
            await SaveAsync(store, Account("acme", owner: "staff-owner", team: ["staff-1"]));
            var posted = Account("acme", owner: "staff-me", team: ["staff-1", "staff-me"]);

            await Handler(store, signedIn: true, canManage: false).UpdatingAsync(new UpdateContentContext(posted), posted.GetOrCreate<AccountTeamPart>());

            var part = posted.GetOrCreate<AccountTeamPart>();
            Assert.Equal("staff-owner", part.OwnerStaffId);
            Assert.Equal(["staff-1"], part.TeamStaffIds);
        });
    }

    [Fact]
    public async Task WithoutThePermission_ANewAccountGetsNoTeam()
    {
        await WithStoreAsync(async store =>
        {
            var posted = Account("new", owner: "staff-me", team: ["staff-me"]);

            await Handler(store, signedIn: true, canManage: false).CreatingAsync(new CreateContentContext(posted), posted.GetOrCreate<AccountTeamPart>());

            var part = posted.GetOrCreate<AccountTeamPart>();
            Assert.Null(part.OwnerStaffId);
            Assert.Empty(part.TeamStaffIds);
        });
    }

    [Fact]
    public async Task WithThePermission_TheTeamChanges()
    {
        await WithStoreAsync(async store =>
        {
            await SaveAsync(store, Account("acme", owner: "staff-owner", team: []));
            var posted = Account("acme", owner: "staff-new", team: ["staff-2"]);

            await Handler(store, signedIn: true, canManage: true).UpdatingAsync(new UpdateContentContext(posted), posted.GetOrCreate<AccountTeamPart>());

            Assert.Equal("staff-new", posted.GetOrCreate<AccountTeamPart>().OwnerStaffId);
        });
    }

    [Fact]
    public async Task WithoutASignedInUser_SuchAsASetupRecipe_TheTeamIsSetAsGiven()
    {
        await WithStoreAsync(async store =>
        {
            var posted = Account("new", owner: "staff-owner", team: ["staff-1"]);

            await Handler(store, signedIn: false, canManage: false).CreatingAsync(new CreateContentContext(posted), posted.GetOrCreate<AccountTeamPart>());

            Assert.Equal("staff-owner", posted.GetOrCreate<AccountTeamPart>().OwnerStaffId);
        });
    }

    private static AccountTeamPartHandler Handler(IStore store, bool signedIn, bool canManage)
    {
        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(auth => auth.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                canManage && requirements.OfType<PermissionRequirement>().All(requirement => requirement.Permission.Name == AccountsPermissions.ManageAccountTeams.Name)
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        var identity = signedIn ? new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1")], "Test") : new ClaimsIdentity();

        return new AccountTeamPartHandler(
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) } },
            authorization.Object,
            store);
    }

    private static ContentItem Account(string id, string owner, string[] team)
    {
        var account = new ContentItem { ContentItemId = id, ContentItemVersionId = id + "-v1", ContentType = "Account", Published = true, Latest = true };

        account.Alter<AccountTeamPart>(part =>
        {
            part.OwnerStaffId = owner;
            part.TeamStaffIds = [.. team];
        });

        return account;
    }

    private static async Task SaveAsync(IStore store, ContentItem account)
    {
        await using var session = store.CreateSession();
        await session.SaveAsync(account, cancellationToken: TestContext.Current.CancellationToken);
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private static async Task WithStoreAsync(Func<IStore, Task> test)
    {
        var path = Path.Combine(Path.GetTempPath(), $"crestapps-account-team-{Guid.NewGuid():N}.db");
        var store = StoreFactory.Create(configuration => configuration.UseSqLite($"Data Source={path};Pooling=False"));

        try
        {
            store.RegisterIndexes([new ContentItemIndexProvider()]);
            await store.InitializeAsync(TestContext.Current.CancellationToken);

            await using (var session = store.CreateSession())
            {
                var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
                await new SchemaBuilder(store.Configuration, transaction).CreateMapIndexTableAsync<ContentItemIndex>(table => table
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
                await transaction.CommitAsync(TestContext.Current.CancellationToken);
            }

            await test(store);
        }
        finally
        {
            TemporarySqliteDatabase.DisposeAndDelete(store, path);
        }
    }
}
