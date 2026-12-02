using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ContentAccessControl.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Queries;

namespace CrestApps.OrchardCore.Tests.Modules.ContentAccessControl;

/// <summary>
/// SEC-P8: a query run from a Liquid template, a Razor view, the queries API or GraphQL returned restricted items to
/// readers outside their roles. It now leaves those out, and only those: items of types that aren't restricted come
/// back as Orchard Core returns them, whatever content permission the reader has, and a query run outside a request
/// (a background task, a workflow, a deployment) is left alone.
/// </summary>
public sealed class RestrictedQueryResultsTests
{
    private static readonly ClaimsPrincipal _anonymous = new(new ClaimsIdentity());

    [Fact]
    public async Task AQuerysResults_LeaveOutARestrictedItem_ForANonMember_AndKeepRowsThatAreNotItems()
    {
        // Arrange
        var row = new JsonObject { ["Title"] = "A column" };
        var manager = Manager(ContentAccessSurfacesTests.Accessor(_anonymous), [ContentAccessSurfacesTests.Restricted(), ContentAccessSurfacesTests.Open(), row]);

        // Act
        var results = await manager.ExecuteQueryAsync(new Query(), new Dictionary<string, object>());

        // Assert
        Assert.Equal(2, results.Items.Count());
        Assert.Same(row, results.Items.Last());
        Assert.Equal("open", Assert.IsType<ContentItem>(results.Items.First()).ContentItemId);
    }

    [Fact]
    public async Task AQuerysResults_KeepARestrictedItem_ForAMember()
    {
        // Arrange
        var member = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "Member")], "Test"));
        var manager = Manager(ContentAccessSurfacesTests.Accessor(member), [ContentAccessSurfacesTests.Restricted(), ContentAccessSurfacesTests.Open()]);

        // Act
        var results = await manager.ExecuteQueryAsync(new Query(), new Dictionary<string, object>());

        // Assert
        Assert.Equal(["restricted", "open"], results.Items.Cast<ContentItem>().Select(item => item.ContentItemId));
    }

    [Fact]
    public async Task AQuerysItemsOfTypesThatAreNotRestricted_ComeBackAsOrchardReturnsThem_WhateverTheReadersPermissions()
    {
        // Arrange: a reader who was given no content permission at all.
        var manager = Manager(ContentAccessSurfacesTests.Accessor(_anonymous), [ContentAccessSurfacesTests.Open("first"), ContentAccessSurfacesTests.Open("second")], new DenyingAuthorizationService());

        // Act
        var results = await manager.ExecuteQueryAsync(new Query(), new Dictionary<string, object>());

        // Assert
        Assert.Equal(["first", "second"], results.Items.Cast<ContentItem>().Select(item => item.ContentItemId));
    }

    [Fact]
    public async Task AQueryRunOutsideARequest_IsFilteredAsAnAnonymousVisitors()
    {
        // Arrange: a workflow e-mailing a query's results, or an AI tool in a background session, has no request.
        var manager = Manager(new HttpContextAccessor(), [ContentAccessSurfacesTests.Restricted(), ContentAccessSurfacesTests.Open()]);

        // Act
        var results = await manager.ExecuteQueryAsync(new Query(), new Dictionary<string, object>());

        // Assert
        Assert.Equal(["open"], results.Items.Cast<ContentItem>().Select(item => item.ContentItemId));
    }

    [Fact]
    public async Task AQuerysRawRows_LeaveOutTheRowsOfARestrictedItem_AndKeepRowsThatNameNoItem()
    {
        // Arrange: a SQL query returning columns, or a search query returning documents.
        var restricted = new JsonObject { ["ContentItemId"] = "restricted", ["DisplayText"] = "Members only" };
        var open = new JsonObject { ["contentItemId"] = "open", ["DisplayText"] = "For everyone" };
        var count = new JsonObject { ["Count"] = 2 };
        var manager = Manager(ContentAccessSurfacesTests.Accessor(_anonymous), [restricted, open, count]);

        // Act
        var results = await manager.ExecuteQueryAsync(new Query(), new Dictionary<string, object>());

        // Assert
        Assert.Equal([open, count], results.Items);
    }

    private static RestrictedContentQueryManager Manager(IHttpContextAccessor accessor, object[] items, IAuthorizationService authorizationService = null)
    {
        var inner = new Mock<IQueryManager>();
        var results = new Mock<IQueryResults>();

        results.SetupProperty(result => result.Items, items);
        inner.Setup(manager => manager.ExecuteQueryAsync(It.IsAny<Query>(), It.IsAny<IDictionary<string, object>>())).ReturnsAsync(results.Object);

        var services = new ServiceCollection()
            .AddSingleton(accessor)
            .AddSingleton(ContentAccessSurfacesTests.Definitions())
            .AddSingleton(authorizationService ?? ContentAccessSurfacesTests.Authorization())
            .AddSingleton<global::CrestApps.OrchardCore.ContentAccessControl.Services.IContentAccessQueryFilter>(new HiddenHitsFilter(id => id == "restricted", accessor))
            .BuildServiceProvider();

        return ActivatorUtilities.CreateInstance<RestrictedContentQueryManager>(services, inner.Object);
    }

    private sealed class DenyingAuthorizationService : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(AuthorizationResult.Failed());

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, string policyName)
            => Task.FromResult(AuthorizationResult.Failed());
    }
}
