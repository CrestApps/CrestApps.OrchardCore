using System.Security.Claims;
using CrestApps.OrchardCore.ContentAccessControl.Indexes;
using CrestApps.OrchardCore.ContentAccessControl.Migrations;
using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.ContentAccessControl;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore;
using OrchardCore.ContentManagement.Records;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Modules.ContentAccessControl;

/// <summary>
/// The published items a reader may not open, for a search that leaves them out by id, such as a product listing's.
/// </summary>
public sealed class ContentAccessHiddenIdsTests
{
    private const string Restricted = "Handbook";
    private const string Open = "Page";

    [Fact]
    public async Task AReader_IsToldEveryPublishedItemWhoseRolesLeaveThemOut()
    {
        // Arrange
        await using var harness = await CreateAsync();

        // Act
        var visitor = await HiddenAsync(harness, RoleBasedContentItemAuthorizationHandlerTests.Visitor(), Restricted, Open);
        var member = await HiddenAsync(harness, RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"), Restricted, Open);
        var editor = await HiddenAsync(harness, RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Editor"), Restricted, Open);

        // Assert: not the item with no role picked, the draft, or the item of a type that isn't restricted.
        Assert.Equal(["editors", "members", "signed-in"], visitor);
        Assert.Equal(["editors"], member);
        Assert.Equal(["members"], editor);
    }

    [Fact]
    public async Task ASearchOfEveryType_IsToldTheItemsOfEveryRestrictedType()
    {
        // Arrange
        await using var harness = await CreateAsync();

        // Act: a search that names no type lists them all.
        var visitor = await HiddenAsync(harness, RoleBasedContentItemAuthorizationHandlerTests.Visitor());

        // Assert
        Assert.Equal(["editors", "members", "signed-in"], visitor);
    }

    [Fact]
    public async Task ARoleSpelledInAnotherCase_LetsItsReadersIn_AsTheItemsOwnPageDoes()
    {
        // Arrange: roles a recipe imported.
        await using var harness = await CreateAsync();
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            await session.SaveAsync(ContentAccessListFilteringTests.CreateItem("lower-case", Restricted, ["editor", "member"], order: 7));
            await session.SaveAsync(ContentAccessListFilteringTests.CreateItem("others", Restricted, ["Partner", "Wholesale"], order: 8));
        });

        // Act
        var member = await HiddenAsync(harness, RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"), Restricted);
        var visitor = await HiddenAsync(harness, RoleBasedContentItemAuthorizationHandlerTests.Visitor(), Restricted);

        // Assert
        Assert.Equal(["editors", "others"], member);
        Assert.Equal(["editors", "lower-case", "members", "others", "signed-in"], visitor);
    }

    [Fact]
    public async Task APublishedItemWithNoRolesIndexedYet_IsHidden()
    {
        // Arrange: saved before the roles were indexed.
        await using var harness = await CreateAsync(indexRoles: false);

        // Act
        var member = await HiddenAsync(harness, RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"), Restricted, Open);

        // Assert
        Assert.Equal(["editors", "everyone", "members", "signed-in"], member);
    }

    [Fact]
    public async Task TheIdsAreReadInOneQuery()
    {
        // Arrange
        await using var harness = await CreateAsync();

        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var counting = new Mock<ISession>(MockBehavior.Strict);
            counting.SetupGet(candidate => candidate.Store).Returns(session.Store);
            counting.Setup(candidate => candidate.BeginTransactionAsync(It.IsAny<CancellationToken>())).Returns((CancellationToken token) => session.BeginTransactionAsync(token));

            // Act
            var hidden = await Restriction(counting.Object).GetHiddenIdsAsync([Restricted, Open], RoleBasedContentItemAuthorizationHandlerTests.Visitor(), TestContext.Current.CancellationToken);

            // Assert: one statement, and nothing else is asked of the session.
            Assert.Equal(3, hidden.Count);
            counting.Verify(candidate => candidate.BeginTransactionAsync(It.IsAny<CancellationToken>()), Times.Once);
        }, commit: false);
    }

    [Fact]
    public async Task NothingIsQueried_WhenNoTypeListedIsRestricted_OrTheReaderSeesEverything()
    {
        // Arrange: any query would throw, since there is no session.
        var restriction = Restriction(session: null);
        var administrator = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, OrchardCoreConstants.Roles.Administrator)], "Test"));

        // Act
        var open = await restriction.GetHiddenIdsAsync([Open], RoleBasedContentItemAuthorizationHandlerTests.Visitor(), TestContext.Current.CancellationToken);
        var everything = await restriction.GetHiddenIdsAsync([Restricted, Open], administrator, TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(open);
        Assert.Empty(everything);
    }

    private static ContentAccessListRestriction Restriction(ISession session)
    {
        var definitions = ContentAccessListFilteringTests.Definitions(new HashSet<string>(StringComparer.Ordinal) { Restricted });

        return new ContentAccessListRestriction(new ContentAccessQueryFilter(definitions, new HttpContextAccessor(), session), definitions);
    }

    private static Task<string[]> HiddenAsync(CalendarTestHarness harness, ClaimsPrincipal reader, params string[] contentTypes)
        => harness.RunAsync(
            async services =>
            {
                var hidden = await Restriction(services.GetRequiredService<ISession>()).GetHiddenIdsAsync(contentTypes, reader, TestContext.Current.CancellationToken);

                return hidden.Order(StringComparer.Ordinal).ToArray();
            },
            commit: false);

    private static async Task<CalendarTestHarness> CreateAsync(bool indexRoles = true)
    {
        var harness = await CalendarTestHarness.CreateAsync(
            createSchema: async schema =>
            {
                await ContentAccessControlMigrations.CreateRoleIndexTableAsync(schema);
                await ContentAccessListFilteringTests.CreateContentItemIndexAsync(schema);
            },
            indexProviders: indexRoles
                ? [new ContentItemIndexProvider(), new ContentAccessRoleIndexProvider(ContentAccessRoleIndexTests.DefinitionServices(Restricted))]
                : [new ContentItemIndexProvider()]);

        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            await session.SaveAsync(ContentAccessListFilteringTests.CreateItem("everyone", Restricted, [], order: 1));
            await session.SaveAsync(ContentAccessListFilteringTests.CreateItem("signed-in", Restricted, [OrchardCoreConstants.Roles.Authenticated], order: 2));
            await session.SaveAsync(ContentAccessListFilteringTests.CreateItem("members", Restricted, ["Member"], order: 3));
            await session.SaveAsync(ContentAccessListFilteringTests.CreateItem("editors", Restricted, ["Editor"], order: 4));
            await session.SaveAsync(ContentAccessListFilteringTests.CreateItem("draft", Restricted, ["Editor"], order: 5, published: false));
            await session.SaveAsync(ContentAccessListFilteringTests.CreateItem("page", Open, ["Editor"], order: 6));
        });

        return harness;
    }
}
