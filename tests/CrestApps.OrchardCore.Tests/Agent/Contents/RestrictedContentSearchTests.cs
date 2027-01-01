using System.Security.Claims;
using CrestApps.OrchardCore.AI.Agent;
using CrestApps.OrchardCore.ContentAccessControl.Indexes;
using CrestApps.OrchardCore.ContentAccessControl.Migrations;
using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.ContentAccessControl;
using CrestApps.OrchardCore.Tests.Modules.ContentAccessControl;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Contents.Services;
using OrchardCore.Contents.ViewModels;
using OrchardCore.DisplayManagement.ModelBinding;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Agent.Contents;

/// <summary>
/// The content searches of the AI tools return whole items. They keep to what Content Access Control lets the caller open:
/// in the query, so counts are right, and for a draft that is restricted further than its published version.
/// </summary>
public sealed class RestrictedContentSearchTests
{
    private const string Restricted = "Handbook";
    private const string Open = "Page";

    [Fact]
    public async Task ACallerOutsideTheRoles_FindsAndCountsOnlyWhatTheyMayOpen()
    {
        // Act
        var (count, found) = await SearchAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Editor"));

        // Assert: "tightened" is live for editors, but its draft is for members, so it is neither counted nor returned.
        Assert.Equal(["open"], count);
        Assert.Equal(["open"], found);
    }

    [Fact]
    public async Task ACallerInTheRoles_FindsEverything()
    {
        // Act
        var (count, found) = await SearchAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"));

        // Assert
        Assert.Equal(["members", "open"], count);
        Assert.Equal(["members", "open"], found);
    }

    [Fact]
    public async Task ACallerOutsideTheRoles_GetsFullPages_WhateverTheirHiddenDrafts()
    {
        // Arrange: every second item is a draft for members of an item that is live for editors.
        await using var harness = await CreateAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Editor"));

        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            for (var number = 0; number < 6; number++)
            {
                var live = ContentAccessListFilteringTests.CreateItem($"item{number}", Restricted, ["Editor"], order: number);
                live.Latest = number % 2 == 0;
                await session.SaveAsync(live);

                if (!live.Latest)
                {
                    var draft = ContentAccessListFilteringTests.CreateItem($"item{number}", Restricted, ["Member"], order: number, published: false);
                    draft.ContentItemVersionId = $"item{number}-v2";
                    await session.SaveAsync(draft);
                }
            }
        });

        // Act
        var (total, page) = await harness.RunAsync(
            async services =>
            {
                var query = await CallerContentsListQuery.QueryAsync(services, new ContentOptionsViewModel(), TestContext.Current.CancellationToken);
                var total = await query.CountAsync(TestContext.Current.CancellationToken);
                var items = await query.Take(2).ListAsync(TestContext.Current.CancellationToken);

                return (total, Ids(items));
            },
            commit: false);

        // Assert
        Assert.Equal(3, total);
        Assert.Equal(2, page.Length);
        Assert.All(page, id => Assert.Contains(id, new[] { "item0", "item2", "item4" }));
    }

    [Theory]
    [InlineData("Editor")]
    [InlineData("Member")]
    public async Task OfMoreDraftsThanCanBeChecked_TheNewestTheCallerMayOpenAreFound_AndEveryOtherItem(string role)
    {
        // Arrange: whether the caller may open them can't be told without loading each one, and there is one too many.
        await using var harness = await CreateAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn(role));
        await harness.RunAsync(AddManyDraftsAsync);

        // Act
        var (found, looked) = await harness.RunAsync(
            async services =>
            {
                var query = await CallerContentsListQuery.QueryAsync(services, new ContentOptionsViewModel(), TestContext.Current.CancellationToken);
                var lookup = await CallerContentsListQuery.QueryAsync(services, new ContentOptionsViewModel(), TestContext.Current.CancellationToken, keepUnchecked: true);
                var kept = await lookup.ListAsync(TestContext.Current.CancellationToken);

                return (
                    Ids(await query.ListAsync(TestContext.Current.CancellationToken)),
                    Ids(await CallerContentsListQuery.WithoutHiddenDraftsAsync(services, kept, TestContext.Current.CancellationToken)));
            },
            commit: false);

        // Assert: a lookup, which shows no count, checks what it found instead.
        Assert.Contains("draft-page", found);
        Assert.Contains("live", found);
        Assert.DoesNotContain("handbook0", found);
        Assert.Equal(role == "Member" ? 1_002 : 2, found.Length);
        Assert.Equal(role == "Member" ? 1_003 : 2, looked.Length);
    }

    [Fact]
    public async Task AnotherRestriction_WithNothingLeftToLoad_LeavesItsDraftsOut()
    {
        // Arrange: a second feature restricts the drafts of every type, and says nothing about this caller's.
        var other = new Mock<IContentListRestriction> { CallBase = true };
        other
            .Setup(restriction => restriction.GetReadablePredicateAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(index => index.Latest);
        await using var harness = await CreateAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"), other.Object);
        await harness.RunAsync(AddManyDraftsAsync);

        // Act
        var found = await harness.RunAsync(
            async services =>
            {
                var query = await CallerContentsListQuery.QueryAsync(services, new ContentOptionsViewModel(), TestContext.Current.CancellationToken);

                return Ids(await query.ListAsync(TestContext.Current.CancellationToken));
            },
            commit: false);

        // Assert: what nobody could check is not shown.
        Assert.Equal(["live"], found);
        other.Verify(restriction => restriction.IsReadableAsync(It.IsAny<ContentItem>(), It.IsAny<ClaimsPrincipal>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("Editor", true)]
    [InlineData("Member", true)]
    [InlineData("Administrator", false)]
    public async Task TheNoteAboutTheLimit_DependsOnTheCaller_AndNotOnWhatIsThere(string role, bool isNoted)
    {
        // Arrange: a site without any draft.
        await using var harness = await CreateAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn(role));

        // Act
        var note = await harness.RunAsync(services => CallerContentsListQuery.GetNoteAsync(services, TestContext.Current.CancellationToken), commit: false);

        // Assert
        Assert.Equal(isNoted, note?.Contains("1,000", StringComparison.Ordinal) == true);
        Assert.Equal(!isNoted, note is null);
    }

    private static async Task<(string[] InTheQuery, string[] Found)> SearchAsync(ClaimsPrincipal caller)
    {
        await using var harness = await CreateAsync(caller);

        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            await session.SaveAsync(ContentAccessListFilteringTests.CreateItem("open", Open, ["Member"], order: 1));
            await session.SaveAsync(ContentAccessListFilteringTests.CreateItem("members", Restricted, ["Member"], order: 2));

            var live = ContentAccessListFilteringTests.CreateItem("tightened", Restricted, ["Editor"], order: 3);
            live.Latest = false;
            await session.SaveAsync(live);

            var draft = ContentAccessListFilteringTests.CreateItem("tightened", Restricted, ["Member"], order: 3, published: false);
            draft.ContentItemVersionId = "tightened-v2";
            await session.SaveAsync(draft);
        });

        return await harness.RunAsync(
            async services =>
            {
                var query = await CallerContentsListQuery.QueryAsync(services, new ContentOptionsViewModel(), TestContext.Current.CancellationToken);
                var items = (await query.ListAsync(TestContext.Current.CancellationToken)).ToList();
                var readable = await CallerContentsListQuery.WithoutHiddenDraftsAsync(services, items, TestContext.Current.CancellationToken);

                Assert.Equal(items.Count, await query.CountAsync(TestContext.Current.CancellationToken));

                return (Ids(items), Ids(readable));
            },
            commit: false);
    }

    // 1,001 drafts for members, the oldest first, an item that is live for everybody here, and a draft nobody restricted.
    private static async Task AddManyDraftsAsync(IServiceProvider services)
    {
        var session = services.GetRequiredService<ISession>();

        for (var number = 0; number <= 1_000; number++)
        {
            var draft = ContentAccessListFilteringTests.CreateItem($"handbook{number}", Restricted, ["Member"], order: number, published: false);
            draft.ModifiedUtc = draft.CreatedUtc;
            await session.SaveAsync(draft);
        }

        await session.SaveAsync(ContentAccessListFilteringTests.CreateItem("live", Restricted, ["Editor", "Member"], order: 2_000));
        await session.SaveAsync(ContentAccessListFilteringTests.CreateItem("draft-page", Open, ["Member"], order: 2_001, published: false));
    }

    private static string[] Ids(IEnumerable<ContentItem> items)
        => [.. items.Select(item => item.ContentItemId).Order(StringComparer.Ordinal)];

    private static Task<CalendarTestHarness> CreateAsync(ClaimsPrincipal caller, params IContentListRestriction[] others)
    {
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = caller } };

        return CalendarTestHarness.CreateAsync(
            services =>
            {
                services
                    .AddSingleton(ContentAccessListFilteringTests.Definitions(new HashSet<string>(StringComparer.Ordinal) { Restricted }))
                    .AddSingleton<IHttpContextAccessor>(accessor)
                    .AddScoped<IContentAccessQueryFilter, ContentAccessQueryFilter>()
                    .AddScoped<IContentListRestriction, ContentAccessListRestriction>()
                    .AddScoped(LatestItems)
                    .AddSingleton(new CallerContentsListQuery(new ServiceCollection().AddScoped(LatestItems)));

                foreach (var other in others)
                {
                    services.AddSingleton(other);
                }
            },
            async schema =>
            {
                await ContentAccessControlMigrations.CreateRoleIndexTableAsync(schema);
                await ContentAccessListFilteringTests.CreateContentItemIndexAsync(schema);
            },
            [new ContentItemIndexProvider(), new ContentAccessRoleIndexProvider(ContentAccessRoleIndexTests.DefinitionServices(Restricted))]);
    }

    // The latest version of every item, as the admin Content Items page lists them, but the ones changed first come first, so
    // a query that needs the newest has to sort them itself.
    private static IContentsAdminListQueryService LatestItems(IServiceProvider services)
    {
        var queryService = new Mock<IContentsAdminListQueryService>();
        queryService
            .Setup(service => service.QueryAsync(It.IsAny<ContentOptionsViewModel>(), It.IsAny<IUpdateModel>()))
            .ReturnsAsync(() => services.GetRequiredService<ISession>().Query<ContentItem>().With<ContentItemIndex>(index => index.Latest).OrderBy(index => index.ModifiedUtc));

        return queryService.Object;
    }
}
