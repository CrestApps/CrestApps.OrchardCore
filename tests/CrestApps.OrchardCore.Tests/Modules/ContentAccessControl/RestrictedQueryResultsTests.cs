using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ContentAccessControl.Queries;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Queries;

namespace CrestApps.OrchardCore.Tests.Modules.ContentAccessControl;

/// <summary>
/// SEC-P8: a query run from a Liquid template, a Razor view, the queries API or GraphQL returned restricted items to
/// readers outside their roles. It now leaves them out, and keeps everything else.
/// </summary>
public sealed class RestrictedQueryResultsTests
{
    private static readonly ClaimsPrincipal _anonymous = new(new ClaimsIdentity());

    [Fact]
    public async Task AQuerysResults_LeaveOutARestrictedItem_ForANonMember_AndKeepRowsThatAreNotItems()
    {
        // Arrange
        var row = new JsonObject { ["Title"] = "A column" };
        var manager = Manager(_anonymous, [ContentAccessSurfacesTests.Restricted(), ContentAccessSurfacesTests.Open(), row]);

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
        var manager = Manager(member, [ContentAccessSurfacesTests.Restricted(), ContentAccessSurfacesTests.Open()]);

        // Act
        var results = await manager.ExecuteQueryAsync(new Query(), new Dictionary<string, object>());

        // Assert
        Assert.Equal(["restricted", "open"], results.Items.Cast<ContentItem>().Select(item => item.ContentItemId));
    }

    private static RestrictedContentQueryManager Manager(ClaimsPrincipal user, object[] items)
    {
        var inner = new Mock<IQueryManager>();
        var results = new Mock<IQueryResults>();

        results.SetupProperty(result => result.Items, items);
        inner.Setup(manager => manager.ExecuteQueryAsync(It.IsAny<Query>(), It.IsAny<IDictionary<string, object>>())).ReturnsAsync(results.Object);

        return new RestrictedContentQueryManager(inner.Object, ContentAccessSurfacesTests.Authorization(), ContentAccessSurfacesTests.Accessor(user));
    }
}
