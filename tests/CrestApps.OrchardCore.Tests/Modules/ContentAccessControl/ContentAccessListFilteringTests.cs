using System.Security.Claims;
using CrestApps.OrchardCore.ContentAccessControl.ContentFields;
using CrestApps.OrchardCore.ContentAccessControl.GraphQL;
using CrestApps.OrchardCore.ContentAccessControl.Indexes;
using CrestApps.OrchardCore.ContentAccessControl.Liquid;
using CrestApps.OrchardCore.ContentAccessControl.Lists;
using CrestApps.OrchardCore.ContentAccessControl.Migrations;
using CrestApps.OrchardCore.ContentAccessControl.Services;
using CrestApps.OrchardCore.ContentAccessControl.Shapes;
using CrestApps.OrchardCore.ContentAccessControl.Taxonomies;
using CrestApps.OrchardCore.Roles.Core.Models;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.ContentAccessControl;
using CrestApps.OrchardCore.Tests.Doubles;
using Fluid;
using Fluid.Values;
using GraphQL;
using GraphQL.Execution;
using GraphQL.Resolvers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore;
using OrchardCore.ContentFields.Fields;
using OrchardCore.ContentFields.ViewModels;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.GraphQL.Queries;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Data;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Implementation;
using OrchardCore.Liquid;
using OrchardCore.Lists.Indexes;
using OrchardCore.Lists.Models;
using OrchardCore.Lists.Services;
using OrchardCore.Navigation;
using OrchardCore.Taxonomies.Core;
using OrchardCore.Taxonomies.Indexing;
using OrchardCore.Taxonomies.Models;
using YesSql;
using ISession = YesSql.ISession;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Modules.ContentAccessControl;

/// <summary>
/// SEC-P8: list parts, the <c>list_items</c> and <c>list_count</c> Liquid filters and taxonomy term pages showed a
/// restricted item's title to readers outside its roles. They now keep, in the query, to the items the reader may open,
/// so a page is still a full page and its links and counts stay right. Members, readers who see everything and items
/// that are not restricted keep what they had.
/// </summary>
public sealed class ContentAccessListFilteringTests
{
    private const string Restricted = "Handbook";
    private const string Open = "Page";
    private const string ListId = "list";
    private const string TermId = "term";

    // In list order: the items whose id starts with "r" are restricted to Member.
    private static readonly string[] _listItems = ["o0", "r1", "o2", "r3", "r4", "o5", "o6", "r7", "o8"];

    [Fact]
    public async Task AListPart_PagesThroughOnlyTheItemsAVisitorMayOpen_WithFullPages()
    {
        // Arrange
        await using var site = await ListSite.CreateAsync();

        // Act
        var pages = await site.PageThroughAsync(RoleBasedContentItemAuthorizationHandlerTests.Visitor(), pageSize: 2);

        // Assert
        Assert.Equal([["o0", "o2"], ["o5", "o6"], ["o8"]], pages);
    }

    [Fact]
    public async Task AListPart_PagesBackThroughOnlyTheItemsAVisitorMayOpen()
    {
        // Arrange
        await using var site = await ListSite.CreateAsync();
        var visitor = RoleBasedContentItemAuthorizationHandlerTests.Visitor();
        var pager = new PagerSlim(new PagerSlimParameters(), 2);

        await site.QueryAsync(visitor, pager);
        await site.QueryAsync(visitor, pager);

        // Act: back from the second page.
        pager.After = null;
        var back = await site.QueryAsync(visitor, pager);

        // Assert
        Assert.Equal(["o0", "o2"], back);
    }

    [Fact]
    public async Task AListPart_ShowsAMemberEveryItem()
    {
        // Arrange
        await using var site = await ListSite.CreateAsync();

        // Act
        var pages = await site.PageThroughAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"), pageSize: 4);

        // Assert
        Assert.Equal(_listItems, pages.SelectMany(page => page));
    }

    [Fact]
    public async Task AListPartsFullPager_CountsAndPagesOnlyTheItemsAVisitorMayOpen()
    {
        // Arrange
        await using var site = await ListSite.CreateAsync();
        var visitor = RoleBasedContentItemAuthorizationHandlerTests.Visitor();

        // Act
        var (count, second) = await site.RunAsync(visitor, async service =>
        {
            var options = new ContainedItemOptions { Status = ContentsStatus.Published };
            var items = await service.QueryContainedItemsAsync(ListId, enableOrdering: true, new Pager(new PagerParameters { Page = 2 }, 2), options);

            return (await service.GetItemCountAsync(ListId, options), items.Select(item => item.ContentItemId).ToList());
        });

        // Assert
        Assert.Equal(5, count);
        Assert.Equal(["o5", "o6"], second);
    }

    [Fact]
    public async Task AListPart_OrderedByDate_PagesThroughOnlyTheItemsAVisitorMayOpen()
    {
        // Arrange
        await using var site = await ListSite.CreateAsync();

        // Act
        var pages = await site.PageThroughAsync(RoleBasedContentItemAuthorizationHandlerTests.Visitor(), pageSize: 2, enableOrdering: false);

        // Assert: newest first.
        Assert.Equal([["o8", "o6"], ["o5", "o2"], ["o0"]], pages);
    }

    [Fact]
    public async Task AnAdministrator_AndTheAdminsLatestItems_GoToOrchardsServiceUnchanged()
    {
        // Arrange
        await using var site = await ListSite.CreateAsync();
        var administrator = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, OrchardCoreConstants.Roles.Administrator)], "Test"));

        // Act
        var all = await site.PageThroughAsync(administrator, pageSize: 20);
        var latest = await site.RunAsync(RoleBasedContentItemAuthorizationHandlerTests.Visitor(), async service =>
            (await service.QueryContainedItemsAsync(ListId, enableOrdering: true, new PagerSlim(new PagerSlimParameters(), 20), new ContainedItemOptions { Status = ContentsStatus.Latest }))
                .Select(item => item.ContentItemId).ToList());

        // Assert
        Assert.Equal(_listItems, all.Single());
        Assert.Equal(_listItems, latest);
    }

    [Fact]
    public async Task TheListLiquidFilters_ReturnAndCountOnlyTheItemsAVisitorMayOpen()
    {
        // Arrange
        await using var site = await ListSite.CreateAsync();

        // Act
        var (items, count, memberCount) = await site.Harness.RunAsync(async services =>
        {
            var context = new LiquidTemplateContext(services, TemplateOptions.Default);
            var input = StringValue.Create(ListId);

            site.Reader = RoleBasedContentItemAuthorizationHandlerTests.Visitor();
            var listed = await ActivatorUtilities.CreateInstance<ContentAccessListItemsFilter>(services).ProcessAsync(input, new FilterArguments(), context);
            var counted = await ActivatorUtilities.CreateInstance<ContentAccessListCountFilter>(services).ProcessAsync(input, new FilterArguments(), context);

            site.Reader = RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member");
            var memberCounted = await ActivatorUtilities.CreateInstance<ContentAccessListCountFilter>(services).ProcessAsync(input, new FilterArguments(), context);

            return (((System.Collections.IEnumerable)listed.ToObjectValue(context)).Cast<ContentItem>().Select(item => item.ContentItemId).ToList(), counted.ToNumberValue(context), memberCounted.ToNumberValue(context));
        }, commit: false);

        // Assert
        Assert.Equal(["o0", "o2", "o5", "o6", "o8"], items);
        Assert.Equal(5, count);
        Assert.Equal(_listItems.Length, memberCount);
    }

    [Fact]
    public async Task ATaxonomyTermPage_ListsAndCountsOnlyTheItemsAVisitorMayOpen()
    {
        // Arrange
        await using var site = await ListSite.CreateAsync();

        // Act
        var (visitor, member) = await site.Harness.RunAsync(async services =>
        {
            var term = new ContentItem { ContentItemId = TermId, ContentType = "Tag" };
            var termPart = term.GetOrCreate<TermPart>();
            var queries = new DefaultContentsTaxonomyListQueryService(
                services.GetRequiredService<ISession>(),
                [new ContentAccessTaxonomyListFilter(services.GetRequiredService<IContentAccessQueryFilter>())],
                NullLogger<DefaultContentsTaxonomyListQueryService>.Instance);

            async Task<(int Count, List<string> Page)> TermPageAsync(ClaimsPrincipal reader)
            {
                site.Reader = reader;
                var query = await queries.QueryAsync(termPart, new Pager(new PagerParameters { Page = 1 }, 3));

                return (await query.CountAsync(TestContext.Current.CancellationToken), (await query.ListAsync(TestContext.Current.CancellationToken)).Select(item => item.ContentItemId).ToList());
            }

            return (await TermPageAsync(RoleBasedContentItemAuthorizationHandlerTests.Visitor()), await TermPageAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member")));
        }, commit: false);

        // Assert: newest first, three to a page.
        Assert.Equal(5, visitor.Count);
        Assert.Equal(["o8", "o6", "o5"], visitor.Page);
        Assert.Equal(_listItems.Length, member.Count);
        Assert.Equal(["o8", "r7", "o6"], member.Page);
    }

    [Fact]
    public async Task AGraphQLContentItemsQuery_LeavesOutARestrictedItem_ForANonMember_AndPagesThroughWhatTheyMayOpen()
    {
        // Arrange
        await using var site = await ListSite.CreateAsync();

        // Act: the steps of Orchard Core's ContentItemsFieldType, with its own ContentItemFilters and this feature's.
        async Task<List<string>> QueryAsync(ClaimsPrincipal reader, int first)
            => await site.Harness.RunAsync(async services =>
            {
                site.Reader = reader;
                var accessor = services.GetRequiredService<IHttpContextAccessor>();
                var definitions = services.GetRequiredService<IContentDefinitionManager>();
                var orchardFilter = new ContentItemFilters(accessor, definitions, ContentAccessSurfacesTests.Authorization(definitions));
                IGraphQLFilter<ContentItem>[] filters = [orchardFilter, new ContentAccessGraphQLFilter(services.GetRequiredService<IContentAccessQueryFilter>())];
                var context = new ResolveFieldContext { RequestServices = services };
                var query = services.GetRequiredService<ISession>().Query<ContentItem>();

                foreach (var filter in filters.Skip(1))
                {
                    query = await filter.PreQueryAsync(query, context);
                }

                IEnumerable<ContentItem> items = await query.With<ContentItemIndex>(index => index.Published)
                    .OrderBy(index => index.CreatedUtc)
                    .Take(first)
                    .ListAsync(TestContext.Current.CancellationToken);

                foreach (var filter in filters)
                {
                    items = await filter.PostQueryAsync(items, context);
                }

                return items.Select(item => item.ContentItemId).ToList();
            }, commit: false);

        var visitor = await QueryAsync(RoleBasedContentItemAuthorizationHandlerTests.Visitor(), first: 3);
        var member = await QueryAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"), first: 3);

        // Assert
        Assert.Equal(["o0", "o2", "o5"], visitor);
        Assert.Equal(["o0", "r1", "o2"], member);
    }

    [Fact]
    public async Task AListPartsGraphQLItems_PageThroughOnlyTheItemsAVisitorMayOpen_WithFullPages()
    {
        // Arrange
        await using var site = await ListSite.CreateAsync();

        async Task<List<string>> ContentItemsAsync(ClaimsPrincipal reader, int skip, int first)
            => await site.Harness.RunAsync(async services =>
            {
                site.Reader = reader;
                var context = new ResolveFieldContext<ListPart>
                {
                    Source = new ContentItem { ContentItemId = ListId, ContentType = "Blog" }.GetOrCreate<ListPart>(),
                    RequestServices = services,
                    Arguments = new Dictionary<string, ArgumentValue>
                    {
                        ["skip"] = new ArgumentValue(skip, ArgumentSource.Literal),
                        ["first"] = new ArgumentValue(first, ArgumentSource.Literal),
                    },
                };

                return (await ContentAccessListItemsResolver.ResolveAsync(context)).Select(item => item.ContentItemId).ToList();
            }, commit: false);

        // Act
        var visitor = RoleBasedContentItemAuthorizationHandlerTests.Visitor();
        var firstPage = await ContentItemsAsync(visitor, skip: 0, first: 2);
        var secondPage = await ContentItemsAsync(visitor, skip: 2, first: 2);
        var member = await ContentItemsAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"), skip: 0, first: 3);

        // Assert
        Assert.Equal(["o0", "o2"], firstPage);
        Assert.Equal(["o5", "o6"], secondPage);
        Assert.Equal(["o0", "r1", "o2"], member);
    }

    [Fact]
    public async Task AContentPickerFieldsDisplay_LeavesOutTheItemsAVisitorMayNotOpen_InTheOrderPicked()
    {
        // Arrange
        await using var site = await ListSite.CreateAsync();
        string[] picked = ["r3", "o2", "r1", "o0"];

        async Task<(string[] Ids, bool SameField)> DisplayAsync(ClaimsPrincipal reader)
            => await site.Harness.RunAsync(async services =>
            {
                site.Reader = reader;
                var field = new ContentPickerField { ContentItemIds = picked };
                var shape = await new ModelShapeFactory().CreateAsync<DisplayContentPickerFieldViewModel>("ContentPickerField", model => model.Field = field);

                await ActivatorUtilities.CreateInstance<RestrictedContentPickerShapeEvents>(services).DisplayingAsync(new ShapeDisplayContext { Shape = shape });

                var displayed = (DisplayContentPickerFieldViewModel)shape;

                return (displayed.ContentItemIds, ReferenceEquals(displayed.Field, field));
            }, commit: false);

        // Act
        var visitor = await DisplayAsync(RoleBasedContentItemAuthorizationHandlerTests.Visitor());
        var member = await DisplayAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"));

        // Assert: a copy of the field is displayed; the item's own field keeps every pick.
        Assert.Equal(["o2", "o0"], visitor.Ids);
        Assert.False(visitor.SameField);
        Assert.Equal(["r3", "o2", "r1", "o0"], member.Ids);
        Assert.True(member.SameField);
    }

    [Fact]
    public async Task AContentPickerFieldsGraphQLItems_LeaveOutTheItemsAVisitorMayNotOpen_InTheOrderPicked()
    {
        // Arrange: the field's own resolver reads the ids of the field it is given, as Orchard Core's does.
        await using var site = await ListSite.CreateAsync();
        var resolver = new RestrictedContentPickerFieldResolver(new FuncFieldResolver<object>(context => ((ContentPickerField)context.Source).ContentItemIds));

        async Task<string[]> ResolveAsync(ClaimsPrincipal reader)
            => await site.Harness.RunAsync(async services =>
            {
                site.Reader = reader;
                var context = new ResolveFieldContext
                {
                    Source = new ContentPickerField { ContentItemIds = ["r3", "o2", "r1", "o0"] },
                    RequestServices = services,
                    UserContext = new global::OrchardCore.Apis.GraphQL.GraphQLUserContext(),
                };

                return (string[])await resolver.ResolveAsync(context);
            }, commit: false);

        // Act
        var visitor = await ResolveAsync(RoleBasedContentItemAuthorizationHandlerTests.Visitor());
        var member = await ResolveAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"));

        // Assert
        Assert.Equal(["o2", "o0"], visitor);
        Assert.Equal(["r3", "o2", "r1", "o0"], member);
    }

    [Fact]
    public async Task TheContentItemIdLiquidFilter_LeavesOutTheItemsAVisitorMayNotView()
    {
        // Arrange
        await using var site = await ListSite.CreateAsync();

        async Task<(List<string> Picked, bool RestrictedOne, bool OpenOne)> LoadAsync(ClaimsPrincipal reader)
            => await site.Harness.RunAsync(async services =>
            {
                site.Reader = reader;
                var context = new LiquidTemplateContext(services, TemplateOptions.Default);
                var filter = ActivatorUtilities.CreateInstance<ContentAccessContentItemFilter>(services);
                var picked = await filter.ProcessAsync(FluidValue.Create(new[] { "r3", "o2", "r1", "o0" }, TemplateOptions.Default), new FilterArguments(), context);
                var restricted = await filter.ProcessAsync(StringValue.Create("r1"), new FilterArguments(), context);
                var open = await filter.ProcessAsync(StringValue.Create("o0"), new FilterArguments(), context);

                return (
                    ((System.Collections.IEnumerable)picked.ToObjectValue(context)).Cast<ContentItem>().Select(item => item.ContentItemId).ToList(),
                    restricted.ToObjectValue(context) is ContentItem,
                    open.ToObjectValue(context) is ContentItem);
            }, commit: false);

        // Act
        var visitor = await LoadAsync(RoleBasedContentItemAuthorizationHandlerTests.Visitor());
        var member = await LoadAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"));

        // Assert
        Assert.Equal(["o2", "o0"], visitor.Picked);
        Assert.False(visitor.RestrictedOne);
        Assert.True(visitor.OpenOne);
        Assert.Equal(["r3", "o2", "r1", "o0"], member.Picked);
        Assert.True(member.RestrictedOne);
    }

    [Fact]
    public async Task APublishedRestrictedItemWithNoRolesIndexedYet_IsHiddenFromEveryoneButAdministrators_InPickers()
    {
        // Arrange: r1's roles are not indexed yet, as while its type is indexed again after its restriction was turned on.
        await using var site = await ListSite.CreateAsync();
        await site.ForgetRolesAsync("r1");
        string[] picked = ["r1", "o0", "r3"];
        var administrator = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, OrchardCoreConstants.Roles.Administrator)], "Test"));

        async Task<string[]> DisplayAsync(ClaimsPrincipal reader)
            => await site.Harness.RunAsync(async services =>
            {
                site.Reader = reader;
                var shape = await new ModelShapeFactory().CreateAsync<DisplayContentPickerFieldViewModel>("ContentPickerField", model => model.Field = new ContentPickerField { ContentItemIds = picked });

                await ActivatorUtilities.CreateInstance<RestrictedContentPickerShapeEvents>(services).DisplayingAsync(new ShapeDisplayContext { Shape = shape });

                return ((DisplayContentPickerFieldViewModel)shape).ContentItemIds;
            }, commit: false);

        // Act
        var member = await DisplayAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"));
        var visitor = await DisplayAsync(RoleBasedContentItemAuthorizationHandlerTests.Visitor());
        var admin = await DisplayAsync(administrator);

        // Assert
        Assert.Equal(["o0", "r3"], member);
        Assert.Equal(["o0"], visitor);
        Assert.Equal(picked, admin);
    }

    [Fact]
    public async Task TheLiquidContentAccessors_ReturnNothingForARestrictedItemOrVersionAVisitorMayNotOpen()
    {
        // Arrange: Orchard Core's own members, then the feature's, as the startups run.
        await using var site = await ListSite.CreateAsync();
        var builder = new TemplateOptionsBuilder();

        builder.ConfigureMemberAccess(strategy =>
        {
            strategy.Register<LiquidContentAccessor, LiquidPropertyAccessor>(ContentAccessLiquidAccessors.ContentItemId, (_, context) => new LiquidPropertyAccessor((LiquidTemplateContext)context, (id, ctx) => Task.FromResult(FluidValue.Create(ListSite.Find(id), ctx.Options))));
            strategy.Register<LiquidContentAccessor, LiquidPropertyAccessor>(ContentAccessLiquidAccessors.ContentItemVersionId, (_, context) => new LiquidPropertyAccessor((LiquidTemplateContext)context, (id, ctx) => Task.FromResult(FluidValue.Create(ListSite.Find(id[..^3]), ctx.Options))));
        });
        builder.ConfigureMemberAccess(ContentAccessLiquidAccessors.Register);
        var options = builder.Build();

        async Task<(bool Restricted, bool RestrictedVersion, bool Open, bool OpenVersion)> ReadAsync(ClaimsPrincipal reader)
            => await site.Harness.RunAsync(async services =>
            {
                site.Reader = reader;
                var context = new LiquidTemplateContext(services, options);

                async Task<bool> FoundAsync(string member, string id)
                {
                    var accessor = options.MemberAccessStrategy.GetAccessor(typeof(LiquidContentAccessor), member, StringComparer.Ordinal);
                    var property = (LiquidPropertyAccessor)(await accessor.GetAsync(new LiquidContentAccessor(), member, context)).ToObjectValue(context);

                    return (await property.GetValueAsync(id)).ToObjectValue(context) is ContentItem;
                }

                return (
                    await FoundAsync(ContentAccessLiquidAccessors.ContentItemId, "r1"),
                    await FoundAsync(ContentAccessLiquidAccessors.ContentItemVersionId, "r1-v1"),
                    await FoundAsync(ContentAccessLiquidAccessors.ContentItemId, "o0"),
                    await FoundAsync(ContentAccessLiquidAccessors.ContentItemVersionId, "o0-v1"));
            }, commit: false);

        // Act
        var visitor = await ReadAsync(RoleBasedContentItemAuthorizationHandlerTests.Visitor());
        var member = await ReadAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"));

        // Assert
        Assert.Equal((false, false, true, true), visitor);
        Assert.Equal((true, true, true, true), member);
    }

    [Fact]
    public async Task TheLiquidContentHandleAndLatestMembers_ReturnNothingForARestrictedItemAVisitorMayNotOpen()
    {
        // Arrange: Orchard Core's own members, which load by handle with no check, then the feature's.
        await using var site = await ListSite.CreateAsync();
        var builder = new TemplateOptionsBuilder();

        builder.ConfigureMemberAccess(strategy =>
        {
            strategy.Register<LiquidContentAccessor, LiquidPropertyAccessor>("Latest", (_, context) => new LiquidPropertyAccessor((LiquidTemplateContext)context, (handle, ctx) => Task.FromResult(FluidValue.Create(ListSite.Find(handle["alias:".Length..]), ctx.Options))));
            strategy.Register<LiquidContentAccessor, FluidValue>((_, handle, context) => Task.FromResult(FluidValue.Create(ListSite.Find(handle["alias:".Length..]), context.Options)));
        });
        builder.ConfigureMemberAccess(ContentAccessLiquidAccessors.Register);
        var options = builder.Build();

        async Task<(bool Restricted, bool RestrictedLatest, bool Open, bool OpenLatest)> ReadAsync(ClaimsPrincipal reader)
            => await site.Harness.RunAsync(async services =>
            {
                site.Reader = reader;
                var context = new LiquidTemplateContext(services, options);

                async Task<bool> ByHandleAsync(string handle)
                {
                    var accessor = options.MemberAccessStrategy.GetAccessor(typeof(LiquidContentAccessor), handle, StringComparer.Ordinal);

                    return (await accessor.GetAsync(new LiquidContentAccessor(), handle, context)).ToObjectValue(context) is ContentItem;
                }

                async Task<bool> LatestAsync(string handle)
                {
                    var accessor = options.MemberAccessStrategy.GetAccessor(typeof(LiquidContentAccessor), "Latest", StringComparer.Ordinal);
                    var property = (LiquidPropertyAccessor)(await accessor.GetAsync(new LiquidContentAccessor(), "Latest", context)).ToObjectValue(context);

                    return (await property.GetValueAsync(handle)).ToObjectValue(context) is ContentItem;
                }

                return (await ByHandleAsync("alias:r1"), await LatestAsync("alias:r1"), await ByHandleAsync("alias:o0"), await LatestAsync("alias:o0"));
            }, commit: false);

        // Act
        var visitor = await ReadAsync(RoleBasedContentItemAuthorizationHandlerTests.Visitor());
        var member = await ReadAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"));

        // Assert
        Assert.Equal((false, false, true, true), visitor);
        Assert.Equal((true, true, true, true), member);
    }

    [Fact]
    public async Task AnItemRestrictedToARoleNameLongerThanTheColumn_IsOpenToTheRolesMembers_AndHiddenFromOthers()
    {
        // Arrange: a role name longer than the index's column.
        await using var site = await ListSite.CreateAsync();
        var longRole = "Members of the " + new string('x', 300);
        await site.Harness.RunAsync(async services => await services.GetRequiredService<ISession>().SaveAsync(ListSite.Item("long", Restricted, [longRole], order: 30)));

        async Task<(bool Hidden, bool Listed)> ReadAsync(ClaimsPrincipal reader)
            => await site.Harness.RunAsync(async services =>
            {
                var filter = services.GetRequiredService<IContentAccessQueryFilter>();
                var hidden = await filter.GetHiddenAsync(["long"], reader, TestContext.Current.CancellationToken);
                var readable = await filter.GetReadablePredicateAsync(reader, TestContext.Current.CancellationToken);
                var listed = await services.GetRequiredService<ISession>().QueryIndex<ContentItemIndex>(readable).Where(index => index.ContentItemId == "long").CountAsync(TestContext.Current.CancellationToken);

                return (hidden.Contains("long"), listed > 0);
            }, commit: false);

        // Act
        var member = await ReadAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn(longRole));
        var other = await ReadAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"));

        // Assert
        Assert.Equal((false, true), member);
        Assert.Equal((true, false), other);
    }

    [Theory]
    [InlineData("ContentItem")]
    [InlineData("contentitem")]
    [InlineData("ContentItem__Teaser")]
    public async Task TheContentItemShape_RendersNothingByTheHandleOfARestrictedItemAVisitorMayNotOpen(string shapeType)
    {
        // Arrange: {% shape "ContentItem", handle: "alias:..." %}, as Orchard Core's shape is built.
        await using var site = await ListSite.CreateAsync();

        async Task<string> HandleAfterDisplayingAsync(ClaimsPrincipal reader, string handle)
            => await site.Harness.RunAsync(async services =>
            {
                site.Reader = reader;
                var shape = new global::OrchardCore.DisplayManagement.Shapes.Shape();
                shape.Metadata.Type = shapeType;
                shape.Properties["Handle"] = handle;

                await ActivatorUtilities.CreateInstance<RestrictedContentItemShapeEvents>(services).DisplayingAsync(new ShapeDisplayContext { Shape = shape, ServiceProvider = services });

                return shape.Properties["Handle"] as string;
            }, commit: false);

        // Act
        var visitorRestricted = await HandleAfterDisplayingAsync(RoleBasedContentItemAuthorizationHandlerTests.Visitor(), "alias:r1");
        var visitorOpen = await HandleAfterDisplayingAsync(RoleBasedContentItemAuthorizationHandlerTests.Visitor(), "alias:o0");
        var memberRestricted = await HandleAfterDisplayingAsync(RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member"), "alias:r1");

        // Assert
        Assert.Null(visitorRestricted);
        Assert.Equal("alias:o0", visitorOpen);
        Assert.Equal("alias:r1", memberRestricted);
    }

    [Fact]
    public async Task TheUpgrade_IndexesEveryRestrictedItemWithNoRows_EvenOneWithALongRoleNoLongerDefined_AndQueuesThemForTheSearchIndexes()
    {
        // Arrange: items published before their type was restricted, or before long role names were indexed: no role rows.
        var longRole = "Members of the " + new string('x', 300);
        var tasks = new List<string>();
        var indexingTasks = new Mock<global::OrchardCore.Indexing.IIndexingTaskManager>();
        indexingTasks.Setup(manager => manager.CreateTaskAsync(It.IsAny<global::OrchardCore.Indexing.Models.CreateIndexingTaskContext>()))
            .Callback((global::OrchardCore.Indexing.Models.CreateIndexingTaskContext task) => tasks.Add(task.RecordId))
            .Returns(Task.CompletedTask);
        var roles = new Mock<global::OrchardCore.Security.Services.IRoleService>();
        roles.Setup(service => service.GetRolesAsync())
            .ReturnsAsync(() => [Mock.Of<global::OrchardCore.Security.IRole>(role => role.RoleName == "Member")]);
        await using var harness = await CalendarTestHarness.CreateAsync(
            services => services
                .AddSingleton(Definitions(new HashSet<string>(StringComparer.Ordinal) { Restricted }))
                .AddSingleton(indexingTasks.Object)
                .AddSingleton(roles.Object)
                .AddScoped<IScopedIndexProvider>(provider => new ContentAccessRoleIndexProvider(provider)),
            async schema =>
            {
                await ContentAccessControlMigrations.CreateRoleIndexTableAsync(schema);
                await CreateContentItemIndexAsync(schema);
            },
            [new ContentItemIndexProvider()]);
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            await session.SaveAsync(ListSite.Item("long", Restricted, [longRole], order: 1));
            await session.SaveAsync(ListSite.Item("short", Restricted, ["Member"], order: 2));
        });
        var before = await harness.RunAsync(VersionsAsync, commit: false);

        // Act
        await harness.RunAsync(async services => Assert.True(await new RestrictedItemsReindexStep(Indexer(services)).RunAsync(new global::CrestApps.OrchardCore.YesSql.Core.Upgrades.ResumableStepContext(), TestContext.Current.CancellationToken)), commit: false);
        var after = await harness.RunAsync(VersionsAsync, commit: false);
        var rows = await harness.RunAsync(
            async services => (await services.GetRequiredService<ISession>().QueryIndex<global::CrestApps.OrchardCore.Roles.Core.Indexes.ContentAccessRoleIndex>().ListAsync(TestContext.Current.CancellationToken)).Select(row => row.ContentItemId).ToList(),
            commit: false);

        // Assert: both can be found by the people allowed to see them, though the long role was renamed or deleted since.
        Assert.True(after["short"] > before["short"]);
        Assert.True(after["long"] > before["long"]);
        Assert.Equal(["long", "short"], rows.Order(StringComparer.Ordinal));
        Assert.Equal(["long", "short"], tasks.Order(StringComparer.Ordinal));

        static async Task<Dictionary<string, long>> VersionsAsync(IServiceProvider services)
        {
            var session = services.GetRequiredService<ISession>();
            var items = await session.Query<ContentItem, ContentItemIndex>().ListAsync(TestContext.Current.CancellationToken);
            var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
            var versions = new Dictionary<string, long>(StringComparer.Ordinal);

            foreach (var item in items)
            {
                await using var command = transaction.Connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = $"SELECT Version FROM Document WHERE Id = {item.Id}";
                versions[item.ContentItemId] = Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture);
            }

            return versions;
        }
    }

    private static RestrictedItemsIndexer Indexer(IServiceProvider services)
        => ActivatorUtilities.CreateInstance<RestrictedItemsIndexer>(services);

    // Every published item of a type, in one go.
    private static Task<(ReindexProgress Progress, bool Done)> IndexItemsAsync(IServiceProvider services, string contentType, Func<ContentTypeDefinition, ContentItem, Task<bool>> include = null)
        => Indexer(services).IndexBatchesAsync([contentType], include, from: default, maxBatches: int.MaxValue);

    // The runs of a step, one after another, each from where the last one got to, until no item is left; returns how many it took.
    private static async Task<int> IndexInRunsAsync(CalendarTestHarness harness, int maxRuns)
    {
        var progress = default(ReindexProgress);

        for (var run = 1; run <= maxRuns; run++)
        {
            (progress, var done) = await harness.RunAsync(services => Indexer(services).IndexBatchesAsync([Restricted], include: null, progress, maxBatches: int.MaxValue), commit: false);

            if (done)
            {
                return run;
            }
        }

        return 0;
    }

    /// <summary>
    /// The stores that copy the search indexes, such as an AI knowledge base, leave a published item out until its roles are
    /// indexed, as lists do. An item nobody picked a role for is then for everyone.
    /// </summary>
    [Fact]
    public async Task ACopyOfTheSearchIndex_LeavesOutAnItemWhoseRolesArentIndexedYet()
    {
        // Arrange
        await using var harness = await CreateSavedItemsHarnessAsync(("staff", ["Member"]), ("open", []));

        // Act
        var before = await ForEveryoneAsync("staff", "open", "not-an-item");
        await harness.RunAsync(services => IndexItemsAsync(services, Restricted), commit: false);
        var after = await ForEveryoneAsync("staff", "open", "not-an-item");

        // Assert
        Assert.Equal([false, false, true], before);
        Assert.Equal([false, true, true], after);

        Task<bool[]> ForEveryoneAsync(params string[] ids)
            => harness.RunAsync(
                async services =>
                {
                    var session = services.GetRequiredService<ISession>();
                    var visibility = new ContentAccessIndexedDocumentVisibility(session, new ContentAccessQueryFilter(services.GetRequiredService<IContentDefinitionManager>(), Mock.Of<IHttpContextAccessor>(), session));
                    var forEveryone = new List<bool>();

                    foreach (var id in ids)
                    {
                        forEveryone.Add(await visibility.IsForEveryoneAsync(id, TestContext.Current.CancellationToken));
                    }

                    return forEveryone.ToArray();
                },
                commit: false);
    }

    /// <summary>
    /// A large site is indexed a few batches at a time, each run going on from where the last one got to.
    /// </summary>
    [Fact]
    public async Task ReIndexing_GoesOnFromWhereTheLastRunGotTo()
    {
        // Arrange
        await using var harness = await CreateReIndexHarnessAsync();

        // Act
        var first = await harness.RunAsync(services => Indexer(services).IndexBatchesAsync([Restricted], include: null, from: default, maxBatches: 1), commit: false);
        var second = await harness.RunAsync(services => Indexer(services).IndexBatchesAsync([Restricted], include: null, first.Progress, maxBatches: 1), commit: false);

        // Assert
        var (_, rows) = await harness.RunAsync(PublishedAndRowsAsync, commit: false);
        Assert.False(first.Done);
        Assert.True(second.Done);
        Assert.Equal(first.Progress, second.Progress);
        Assert.Equal(["a", "b"], rows);
    }

    [Fact]
    public async Task ReIndexing_LeavesAnItemDeletedBetweenReadingAndWriting_Deleted()
    {
        // Arrange: Orchard Core deletes an item (a save that doesn't check concurrency) after the batch was read.
        await using var harness = await CreateReIndexHarnessAsync();
        var deleted = false;

        // Act
        await harness.RunAsync(services => IndexItemsAsync(services, Restricted, include: async (_, item) =>
        {
            if (item.ContentItemId == "a" && !deleted)
            {
                deleted = true;
                await ChangeAsync(harness, "a", item => item.Published = item.Latest = false, checkConcurrency: false);
            }

            return true;
        }), commit: false);

        // Assert: the deleted item isn't published again, the other is indexed.
        var (published, rows) = await harness.RunAsync(PublishedAndRowsAsync, commit: false);
        Assert.Equal(["b"], published);
        Assert.Equal(["b"], rows);
    }

    [Fact]
    public async Task ReIndexing_ABatchAnEditorKeepsChanging_IndexesEachItemOnItsOwn_OnTheLastTry()
    {
        // Arrange: an editor saves "a" (checking concurrency) every time the batch is read, so the batch never commits.
        await using var harness = await CreateReIndexHarnessAsync();
        var edits = 0;

        // Act
        await harness.RunAsync(services => IndexItemsAsync(services, Restricted, include: async (_, item) =>
        {
            if (item.ContentItemId == "a")
            {
                edits++;
                await ChangeAsync(harness, "a", item => item.DisplayText = "Edit " + edits, checkConcurrency: true);
            }

            return true;
        }), commit: false);

        // Assert: both items are indexed, the one that kept changing included.
        var (published, rows) = await harness.RunAsync(PublishedAndRowsAsync, commit: false);
        Assert.Equal(3, edits);
        Assert.Equal(["a", "b"], published);
        Assert.Equal(["a", "b"], rows);
    }

    /// <summary>
    /// #1800: one item that can't be saved, because an index provider fails on it, stopped the reindex at its batch for good. It
    /// is skipped once five runs could not index it.
    /// </summary>
    [Fact]
    public async Task ReIndexing_SkipsAnItemThatCantBeSaved_AndIndexesTheOthers()
    {
        // Arrange: 150 items in two batches, one of the first batch with a value an index can't hold.
        var logger = new WarningLogger();
        await using var harness = await CreateSavedItemsHarnessAsync([.. Enumerable.Range(1, 150).Select(number => ($"i{number:000}", (string[])["Member"]))], services => services
            .AddSingleton<ILogger<RestrictedItemsIndexer>>(logger)
            .AddScoped<IScopedIndexProvider>(_ => new FailingIndexProvider(item => item.ContentItemId == "i042")));

        // Act
        var runs = await IndexInRunsAsync(harness, maxRuns: 10);

        // Assert
        var (published, rows) = await harness.RunAsync(PublishedAndRowsAsync, commit: false);
        Assert.Equal(RestrictedItemsIndexer.MaxFailedRuns, runs);
        Assert.Equal(150, published.Count);
        Assert.Equal(149, rows.Count);
        Assert.DoesNotContain("i042", rows);
        Assert.Equal("Content Access Control could not index the roles of the content item 'i042' and skipped it; it is indexed when next saved.", logger.Warnings[^1]);
    }

    /// <summary>
    /// An item whose stored document can't be read fails the read of its whole batch.
    /// </summary>
    [Fact]
    public async Task ReIndexing_SkipsAnItemThatCantBeRead_AndIndexesTheOthers()
    {
        // Arrange
        await using var harness = await CreateSavedItemsHarnessAsync([.. Enumerable.Range(1, 12).Select(number => ($"i{number:000}", (string[])["Member"]))]);
        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await using var command = transaction.Connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "UPDATE Document SET Content = '{ not json' WHERE Id = (SELECT DocumentId FROM ContentItemIndex WHERE ContentItemId = 'i005')";
            Assert.Equal(1, await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
        });

        // Act
        var runs = await IndexInRunsAsync(harness, maxRuns: 10);

        // Assert
        var rows = await harness.RunAsync(
            async services => (await services.GetRequiredService<ISession>().QueryIndex<global::CrestApps.OrchardCore.Roles.Core.Indexes.ContentAccessRoleIndex>().ListAsync(TestContext.Current.CancellationToken)).Select(row => row.ContentItemId).ToList(),
            commit: false);
        Assert.Equal(RestrictedItemsIndexer.MaxFailedRuns, runs);
        Assert.Equal(11, rows.Count);
        Assert.DoesNotContain("i005", rows);
    }

    /// <summary>
    /// When every item fails, it isn't the items: skipping them would leave the whole type hidden. The step stays where it is
    /// and runs again.
    /// </summary>
    /// <param name="count">How many items there are.</param>
    [Theory]
    [InlineData(20)]
    [InlineData(6)]
    [InlineData(1)]
    public async Task ReIndexing_WhenEveryItemFails_SkipsNothing(int count)
    {
        // Arrange
        await using var harness = await CreateSavedItemsHarnessAsync([.. Enumerable.Range(1, count).Select(number => ($"i{number:000}", (string[])["Member"]))], services => services
            .AddScoped<IScopedIndexProvider>(_ => new FailingIndexProvider(_ => true)));

        // Act and assert: the last run fails instead of skipping, and so does each one after it from the same place.
        var last = new ReindexProgress(0, RestrictedItemsIndexer.MaxFailedRuns - 1);
        var (progress, done) = await harness.RunAsync(services => IndexItemsAsync(services, Restricted), commit: false);
        Assert.Equal(new ReindexProgress(0, 1), progress);
        Assert.False(done);
        await Assert.ThrowsAnyAsync<Exception>(() => harness.RunAsync(services => Indexer(services).IndexBatchesAsync([Restricted], include: null, last, maxBatches: int.MaxValue), commit: false));
    }

    /// <summary>
    /// A database that is busy, or an index table that is missing for a while, isn't the items' fault, however few they are.
    /// </summary>
    [Fact]
    public async Task ReIndexing_WhenItemsFailForAWhile_IndexesThemLater()
    {
        // Arrange: six items, which can't be saved in the first two runs.
        var works = false;
        await using var harness = await CreateSavedItemsHarnessAsync([.. Enumerable.Range(1, 6).Select(number => ($"i{number:000}", (string[])["Member"]))], services => services
            .AddScoped<IScopedIndexProvider>(_ => new FailingIndexProvider(_ => !works)));

        // Act
        var first = await harness.RunAsync(services => IndexItemsAsync(services, Restricted), commit: false);
        var second = await harness.RunAsync(services => Indexer(services).IndexBatchesAsync([Restricted], include: null, first.Progress, maxBatches: int.MaxValue), commit: false);
        works = true;
        var third = await harness.RunAsync(services => Indexer(services).IndexBatchesAsync([Restricted], include: null, second.Progress, maxBatches: int.MaxValue), commit: false);

        // Assert
        var (_, rows) = await harness.RunAsync(PublishedAndRowsAsync, commit: false);
        Assert.Equal((new ReindexProgress(0, 2), false), second);
        Assert.True(third.Done);
        Assert.Equal(0, third.Progress.FailedRuns);
        Assert.Equal(6, rows.Count);
    }

    [Theory]
    [InlineData(null, 0, 0)]
    [InlineData("0", 0, 0)]
    [InlineData("1234", 1234, 0)]
    [InlineData("1234|3", 1234, 3)]
    public void ReindexProgress_IsKeptAsText(string text, long lastId, int failedRuns)
    {
        // Act
        var progress = ReindexProgress.Parse(text);

        // Assert
        Assert.Equal(new ReindexProgress(lastId, failedRuns), progress);
        Assert.Equal(text ?? "0", progress.ToString());
    }

    private sealed class WarningLogger : ILogger<RestrictedItemsIndexer>
    {
        public List<string> Warnings { get; } = [];

        public IDisposable BeginScope<TState>(TState state)
            => null;

        public bool IsEnabled(LogLevel logLevel)
            => logLevel == LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }

    // An index of another module that fails on some items once they are saved again.
    private sealed class FailingIndexProvider : IndexProvider<ContentItem>, IScopedIndexProvider
    {
        private readonly Func<ContentItem, bool> _fails;

        public FailingIndexProvider(Func<ContentItem, bool> fails)
        {
            _fails = fails;
        }

        public override void Describe(DescribeContext<ContentItem> context)
            => context.For<FailingIndex>()
                .When(_fails)
                .Map(FailingIndex (item) => throw new InvalidOperationException($"'{item.ContentItemId}' has a value the index can't hold."));
    }

    private sealed class FailingIndex : MapIndex
    {
        public string ContentItemId { get; set; }
    }

    private static Task<CalendarTestHarness> CreateReIndexHarnessAsync()
        => CreateSavedItemsHarnessAsync(("a", ["Member"]), ("b", ["Member"]));

    // Items of the restricted type saved before their roles were indexed: no role rows yet.
    private static Task<CalendarTestHarness> CreateSavedItemsHarnessAsync(params (string Id, string[] Roles)[] items)
        => CreateSavedItemsHarnessAsync(items, configureServices: null);

    private static async Task<CalendarTestHarness> CreateSavedItemsHarnessAsync((string Id, string[] Roles)[] items, Action<IServiceCollection> configureServices)
    {
        var harness = await CalendarTestHarness.CreateAsync(
            services =>
            {
                services
                    .AddSingleton(Definitions(new HashSet<string>(StringComparer.Ordinal) { Restricted }))
                    .AddScoped<IScopedIndexProvider>(provider => new ContentAccessRoleIndexProvider(provider));
                configureServices?.Invoke(services);
            },
            async schema =>
            {
                await ContentAccessControlMigrations.CreateRoleIndexTableAsync(schema);
                await CreateContentItemIndexAsync(schema);
                await schema.CreateMapIndexTableAsync<FailingIndex>(table => table.Column<string>(nameof(FailingIndex.ContentItemId), column => column.WithLength(26)));
            },
            [new ContentItemIndexProvider()]);

        await harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            for (var order = 0; order < items.Length; order++)
            {
                await session.SaveAsync(ListSite.Item(items[order].Id, Restricted, items[order].Roles, order));
            }
        });

        return harness;
    }

    // Another request changing the published item, as an editor or Orchard Core's delete does.
    private static Task ChangeAsync(CalendarTestHarness harness, string contentItemId, Action<ContentItem> change, bool checkConcurrency)
        => harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var item = await session.Query<ContentItem, ContentItemIndex>(index => index.ContentItemId == contentItemId && index.Published).FirstOrDefaultAsync(TestContext.Current.CancellationToken);

            change(item);
            await session.SaveAsync(item, checkConcurrency, cancellationToken: TestContext.Current.CancellationToken);
        });

    private static async Task<(List<string> Published, List<string> Rows)> PublishedAndRowsAsync(IServiceProvider services)
    {
        var session = services.GetRequiredService<ISession>();
        var published = (await session.QueryIndex<ContentItemIndex>(index => index.Published).ListAsync(TestContext.Current.CancellationToken)).Select(index => index.ContentItemId).Order(StringComparer.Ordinal).ToList();
        var rows = (await session.QueryIndex<global::CrestApps.OrchardCore.Roles.Core.Indexes.ContentAccessRoleIndex>().ListAsync(TestContext.Current.CancellationToken)).Select(row => row.ContentItemId).Order(StringComparer.Ordinal).ToList();

        return (published, rows);
    }

    [Fact]
    public async Task AFailingCheck_RendersTheContentItemShapeAndThePickerFieldEmpty()
    {
        // Arrange: the role index can't be read (a timeout), so every check throws.
        await using var site = await ListSite.CreateAsync();
        var handles = new Mock<IContentHandleManager>();
        handles.Setup(manager => manager.GetContentItemIdAsync(It.IsAny<string>())).ThrowsAsync(new TimeoutException());

        // Act
        var (handle, picked) = await site.Harness.RunAsync(async services =>
        {
            var failing = new ServiceCollection()
                .AddSingleton(handles.Object)
                .AddSingleton(services.GetRequiredService<ContentAccessReadableItems>())
                .AddSingleton(typeof(Microsoft.Extensions.Logging.ILogger<>), typeof(NullLogger<>))
                .AddSingleton<IContentAccessQueryFilter>(new FailingQueryFilter())
                .BuildServiceProvider();
            var shape = new global::OrchardCore.DisplayManagement.Shapes.Shape();
            shape.Metadata.Type = RestrictedContentItemShapeEvents.ShapeType;
            shape.Properties["Handle"] = "alias:o0";
            var field = await new ModelShapeFactory().CreateAsync<DisplayContentPickerFieldViewModel>("ContentPickerField", model => model.Field = new ContentPickerField { ContentItemIds = ["o0", "r1"] });

            await ActivatorUtilities.CreateInstance<RestrictedContentItemShapeEvents>(failing).DisplayingAsync(new ShapeDisplayContext { Shape = shape, ServiceProvider = failing });
            await ActivatorUtilities.CreateInstance<RestrictedContentPickerShapeEvents>(failing).DisplayingAsync(new ShapeDisplayContext { Shape = field });

            return (shape.Properties["Handle"] as string, ((DisplayContentPickerFieldViewModel)field).ContentItemIds);
        }, commit: false);

        // Assert
        Assert.Null(handle);
        Assert.Empty(picked);
    }

    private sealed class FailingQueryFilter : IContentAccessQueryFilter
    {
        public ClaimsPrincipal GetReader()
            => new(new ClaimsIdentity());

        public Task<System.Linq.Expressions.Expression<Func<ContentItemIndex, bool>>> GetReadablePredicateAsync(ClaimsPrincipal reader, CancellationToken cancellationToken = default)
            => throw new TimeoutException();

        public Task<IReadOnlySet<string>> GetHiddenAsync(IReadOnlyCollection<string> contentItemIds, ClaimsPrincipal reader, CancellationToken cancellationToken = default)
            => throw new TimeoutException();

        public Task<IReadOnlyCollection<string>> GetHiddenIdsAsync(IReadOnlyCollection<string> contentTypes, ClaimsPrincipal reader, CancellationToken cancellationToken = default)
            => throw new TimeoutException();
    }

    [Fact]
    public async Task TheRoleIndex_TellsWhichHitsAReaderMayNotOpen_WithoutLoadingThem()
    {
        // Arrange
        await using var site = await ListSite.CreateAsync();
        string[] ids = ["o0", "r1", "r3", "missing"];

        // Act
        var (visitor, member) = await site.Harness.RunAsync(async services =>
        {
            var filter = services.GetRequiredService<IContentAccessQueryFilter>();

            return (
                await filter.GetHiddenAsync(ids, RoleBasedContentItemAuthorizationHandlerTests.Visitor(), TestContext.Current.CancellationToken),
                await filter.GetHiddenAsync(ids, RoleBasedContentItemAuthorizationHandlerTests.SignedIn("member"), TestContext.Current.CancellationToken));
        }, commit: false);

        // Assert: role names compare as the authorization handler compares them.
        Assert.Equal(["r1", "r3"], visitor.Order(StringComparer.Ordinal));
        Assert.Empty(member);
    }

    [Fact]
    public async Task ANeverPublishedDraft_IsLeftToTheAuthorizationHandler_AndAPublishedItemWithNoRolesIndexedFailsClosed()
    {
        // Arrange
        await using var site = await ListSite.CreateAsync();
        await site.Harness.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();

            await session.SaveAsync(ListSite.Item("draft", Restricted, ["Member"], order: 20, published: false));
        });

        // Act
        var found = await site.Harness.RunAsync(async services =>
        {
            site.Reader = RoleBasedContentItemAuthorizationHandlerTests.SignedIn("Member");
            var readable = await services.GetRequiredService<IContentAccessQueryFilter>().GetReadablePredicateAsync(site.Reader, TestContext.Current.CancellationToken);

            return (await services.GetRequiredService<ISession>().QueryIndex<ContentItemIndex>(readable).ListAsync(TestContext.Current.CancellationToken))
                .Select(index => index.ContentItemId)
                .ToHashSet(StringComparer.Ordinal);
        }, commit: false);

        // Assert
        Assert.Contains("draft", found);
        Assert.Contains("r1", found);
    }

    [Fact]
    public async Task TurningTheRestrictionOnForATypeWithItems_IndexesTheirRoles_AndTurningItOffRemovesThem()
    {
        // Arrange: the items were saved while their type was not restricted.
        var restrictedTypes = new HashSet<string>(StringComparer.Ordinal);
        await using var harness = await CalendarTestHarness.CreateAsync(
            services => services
                .AddSingleton(Definitions(restrictedTypes))
                .AddScoped<IScopedIndexProvider>(provider => new ContentAccessRoleIndexProvider(provider)),
            async schema =>
            {
                await ContentAccessControlMigrations.CreateRoleIndexTableAsync(schema);
                await CreateContentItemIndexAsync(schema);
            },
            [new ContentItemIndexProvider()]);
        await harness.RunAsync(async services => await services.GetRequiredService<ISession>().SaveAsync(ListSite.Item("o9", Open, ["Member"], order: 9)));

        // Act
        restrictedTypes.Add(Open);
        await harness.RunAsync(services => IndexItemsAsync(services, Open), commit: false);
        var on = await harness.RunAsync(RoleRowsAsync, commit: false);

        restrictedTypes.Clear();
        await harness.RunAsync(services => IndexItemsAsync(services, Open), commit: false);
        var off = await harness.RunAsync(RoleRowsAsync, commit: false);

        // Assert
        Assert.Equal(["o9:Member"], on);
        Assert.Empty(off);

        static async Task<List<string>> RoleRowsAsync(IServiceProvider services)
            => [.. (await services.GetRequiredService<ISession>().QueryIndex<global::CrestApps.OrchardCore.Roles.Core.Indexes.ContentAccessRoleIndex>().ListAsync(TestContext.Current.CancellationToken))
                .Select(row => $"{row.ContentItemId}:{row.RoleName}")];
    }

    internal static IContentDefinitionManager Definitions(ISet<string> restrictedTypes)
    {
        var definitions = new Mock<IContentDefinitionManager>();

        definitions.Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>()))
            .ReturnsAsync((string name) => ContentAccessRoleIndexTests.TypeDefinition(name, restrictedTypes.Contains(name)));
        definitions.Setup(manager => manager.ListTypeDefinitionsAsync())
            .ReturnsAsync(() => [ContentAccessRoleIndexTests.TypeDefinition(Restricted, restrictedTypes.Contains(Restricted)), ContentAccessRoleIndexTests.TypeDefinition(Open, restrictedTypes.Contains(Open))]);

        return definitions.Object;
    }

    internal static ContentItem CreateItem(string id, string type, string[] roles, int order, bool published = true)
        => ListSite.Item(id, type, roles, order, published);

    internal static async Task CreateContentItemIndexAsync(ISchemaBuilder schema)
        => await schema.CreateMapIndexTableAsync<ContentItemIndex>(table => table
            .Column<string>("ContentItemId", column => column.WithLength(26))
            .Column<string>("ContentItemVersionId", column => column.WithLength(26))
            .Column<bool>("Latest")
            .Column<bool>("Published")
            .Column<string>("ContentType", column => column.WithLength(255))
            .Column<DateTime>("ModifiedUtc", column => column.Nullable())
            .Column<DateTime>("PublishedUtc", column => column.Nullable())
            .Column<DateTime>("CreatedUtc", column => column.Nullable())
            .Column<string>("Owner", column => column.Nullable().WithLength(255))
            .Column<string>("Author", column => column.Nullable().WithLength(255))
            .Column<string>("DisplayText", column => column.Nullable().WithLength(255)));

    /// <summary>
    /// A list and a taxonomy term holding <see cref="_listItems"/>, with Orchard's container service wrapped as the
    /// feature wraps it.
    /// </summary>
    private sealed class ListSite : IAsyncDisposable
    {
        private readonly ReaderAccessor _accessor;

        private ListSite(CalendarTestHarness harness, ReaderAccessor accessor)
        {
            Harness = harness;
            _accessor = accessor;
        }

        public CalendarTestHarness Harness { get; }

        public ClaimsPrincipal Reader
        {
            get => _accessor.HttpContext.User;
            set => _accessor.HttpContext.User = value;
        }

        public static async Task<ListSite> CreateAsync()
        {
            var accessor = new ReaderAccessor { HttpContext = new DefaultHttpContext() };
            var contents = new Mock<IContentManager>();

            contents.Setup(manager => manager.LoadAsync(It.IsAny<ContentItem>())).ReturnsAsync((ContentItem item) => item);
            contents.Setup(manager => manager.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<VersionOptions>()))
                .ReturnsAsync((IEnumerable<string> ids, VersionOptions _) => ids.Select(Find).Where(item => item is not null).ToList());
            contents.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
                .ReturnsAsync((string id, VersionOptions _) => Find(id));
            contents.Setup(manager => manager.GetVersionAsync(It.IsAny<string>()))
                .ReturnsAsync((string versionId) => versionId.EndsWith("-v1", StringComparison.Ordinal) ? Find(versionId[..^3]) : null);

            var harness = await CalendarTestHarness.CreateAsync(
                services => services
                    .AddSingleton(Definitions(new HashSet<string>(StringComparer.Ordinal) { Restricted }))
                    .AddSingleton<IHttpContextAccessor>(accessor)
                    .AddSingleton(contents.Object)
                    .AddScoped<IContentAccessQueryFilter, ContentAccessQueryFilter>()
                    .AddScoped<ContentAccessReadableItems>()
                    .AddSingleton(Handles())
                    .AddSingleton(provider => ContentAccessSurfacesTests.Authorization(provider.GetRequiredService<IContentDefinitionManager>()))
                    .AddScoped<IContainerService>(provider => new ContentAccessContainerService(
                        new ContainerService(provider.GetRequiredService<ISession>(), contents.Object, accessor),
                        provider.GetRequiredService<ISession>(),
                        contents.Object,
                        provider.GetRequiredService<IContentAccessQueryFilter>())),
                async schema =>
                {
                    await ContentAccessControlMigrations.CreateRoleIndexTableAsync(schema);
                    await CreateContentItemIndexAsync(schema);
                    await schema.CreateMapIndexTableAsync<ContainedPartIndex>(table => table
                        .Column<string>("ContentItemId", column => column.WithLength(26))
                        .Column<string>("ListContentItemId", column => column.WithLength(26))
                        .Column<string>("ListContentType", column => column.WithLength(255))
                        .Column<int>("Order")
                        .Column<bool>("Published")
                        .Column<bool>("Latest")
                        .Column<string>("DisplayText", column => column.Nullable().WithLength(255)));
                    await schema.CreateMapIndexTableAsync<TaxonomyIndex>(table => table
                        .Column<string>("TaxonomyContentItemId", column => column.WithLength(26))
                        .Column<string>("ContentItemId", column => column.WithLength(26))
                        .Column<string>("ContentType", column => column.WithLength(255))
                        .Column<string>("ContentPart", column => column.WithLength(255))
                        .Column<string>("ContentField", column => column.WithLength(255))
                        .Column<string>("TermContentItemId", column => column.WithLength(26))
                        .Column<bool>("Published")
                        .Column<bool>("Latest"));
                },
                [
                    new ContentItemIndexProvider(),
                    new TestContainedPartIndexProvider(),
                    new TestTaxonomyIndexProvider(),
                    new ContentAccessRoleIndexProvider(ContentAccessRoleIndexTests.DefinitionServices(Restricted)),
                ]);

            await harness.RunAsync(async services =>
            {
                var session = services.GetRequiredService<ISession>();

                for (var order = 0; order < _listItems.Length; order++)
                {
                    var id = _listItems[order];

                    await session.SaveAsync(Item(id, id.StartsWith('r') ? Restricted : Open, ["Member"], order));
                }
            });

            return new ListSite(harness, accessor);
        }

        private static IContentHandleManager Handles()
        {
            var handles = new Mock<IContentHandleManager>();

            handles.Setup(manager => manager.GetContentItemIdAsync(It.IsAny<string>()))
                .ReturnsAsync((string handle) => handle.StartsWith("alias:", StringComparison.Ordinal) ? handle["alias:".Length..] : null);

            return handles.Object;
        }

        // The published item of the list with this id, as the content manager loads it.
        public static ContentItem Find(string id)
        {
            var order = Array.IndexOf(_listItems, id);

            return order < 0 ? null : Item(id, id.StartsWith('r') ? Restricted : Open, ["Member"], order);
        }

        public static ContentItem Item(string id, string type, string[] roles, int order, bool published = true)
        {
            var item = new ContentItem
            {
                ContentItemId = id,
                ContentItemVersionId = id + "-v1",
                ContentType = type,
                DisplayText = id,
                Published = published,
                Latest = true,
                CreatedUtc = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc).AddHours(order),
            };

            item.Weld(new RolePickerPart { RoleNames = roles });
            item.Weld(new ContainedPart { ListContentItemId = ListId, ListContentType = "Blog", Order = order });

            return item;
        }

        // Takes an item's role rows out of the index, as before its type's items are indexed again.
        public Task ForgetRolesAsync(string contentItemId)
            => Harness.RunAsync(async services =>
            {
                var transaction = await services.GetRequiredService<ISession>().BeginTransactionAsync(TestContext.Current.CancellationToken);
                await using var command = transaction.Connection.CreateCommand();

                command.Transaction = transaction;
                command.CommandText = $"DELETE FROM {nameof(global::CrestApps.OrchardCore.Roles.Core.Indexes.ContentAccessRoleIndex)} WHERE {nameof(global::CrestApps.OrchardCore.Roles.Core.Indexes.ContentAccessRoleIndex.ContentItemId)} = '{contentItemId}'";
                await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
            });

        public Task<T> RunAsync<T>(ClaimsPrincipal reader, Func<IContainerService, Task<T>> work)
            => Harness.RunAsync(services =>
            {
                Reader = reader;

                return work(services.GetRequiredService<IContainerService>());
            }, commit: false);

        public Task<List<string>> QueryAsync(ClaimsPrincipal reader, PagerSlim pager, bool enableOrdering = true)
            => RunAsync(reader, async service => (await service.QueryContainedItemsAsync(ListId, enableOrdering, pager, new ContainedItemOptions { Status = ContentsStatus.Published }))
                .Select(item => item.ContentItemId)
                .ToList());

        // Follows the "older" link of Orchard's list part until there is none.
        public async Task<List<List<string>>> PageThroughAsync(ClaimsPrincipal reader, int pageSize, bool enableOrdering = true)
        {
            var pages = new List<List<string>>();
            var pager = new PagerSlim(new PagerSlimParameters(), pageSize);

            do
            {
                pager.Before = null;
                pages.Add(await QueryAsync(reader, pager, enableOrdering));
            }
            while (pager.After is not null && pages.Count < 20);

            return pages;
        }

        public ValueTask DisposeAsync()
            => Harness.DisposeAsync();
    }

    // Holds one request for the whole test: Orchard's HttpContextAccessor keeps it per async flow.
    private sealed class ReaderAccessor : IHttpContextAccessor
    {
        public HttpContext HttpContext { get; set; }
    }

    // Orchard Core's own providers need their services; these write the same rows for the items the tests save.
    private sealed class TestContainedPartIndexProvider : IndexProvider<ContentItem>
    {
        public override void Describe(DescribeContext<ContentItem> context)
            => context.For<ContainedPartIndex>()
                .When(contentItem => contentItem.Has<ContainedPart>())
                .Map(contentItem => new ContainedPartIndex
                {
                    ContentItemId = contentItem.ContentItemId,
                    ListContentItemId = contentItem.Get<ContainedPart>(nameof(ContainedPart)).ListContentItemId,
                    ListContentType = contentItem.Get<ContainedPart>(nameof(ContainedPart)).ListContentType,
                    Order = contentItem.Get<ContainedPart>(nameof(ContainedPart)).Order,
                    Published = contentItem.Published,
                    Latest = contentItem.Latest,
                    DisplayText = contentItem.DisplayText,
                });
    }

    private sealed class TestTaxonomyIndexProvider : IndexProvider<ContentItem>
    {
        public override void Describe(DescribeContext<ContentItem> context)
            => context.For<TaxonomyIndex>()
                .When(contentItem => contentItem.Published && contentItem.Has<ContainedPart>())
                .Map(contentItem => new TaxonomyIndex
                {
                    TaxonomyContentItemId = "taxonomy",
                    ContentItemId = contentItem.ContentItemId,
                    ContentType = contentItem.ContentType,
                    ContentPart = contentItem.ContentType,
                    ContentField = "Tags",
                    TermContentItemId = TermId,
                    Published = contentItem.Published,
                    Latest = contentItem.Latest,
                });
    }
}
