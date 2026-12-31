using System.Security.Claims;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Mcp.Handlers;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Json;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Mcp;

/// <summary>
/// SEC-A14: the MCP content resources returned any item, drafts included, to any MCP caller, with no content permission
/// check, and listed every item of a type at once.
/// </summary>
public sealed class ContentResourceAuthorizationTests
{
    [Fact]
    public async Task ContentById_WithoutViewContent_ReturnsNothing()
    {
        var item = new ContentItem { ContentItemId = "item-1", ContentType = "Page", Published = true, Latest = true };
        var handler = CreateByIdHandler(item);

        var result = await handler.ReadAsync(Resource(), new Dictionary<string, string> { ["contentItemId"] = "item-1" }, TestContext.Current.CancellationToken);

        Assert.DoesNotContain("item-1\"", Text(result));
        Assert.Contains("not found", Text(result), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ContentById_ADraftVersion_IsDenied_ToACallerWhoMayOnlyView()
    {
        var draft = new ContentItem { ContentItemId = "item-1", ContentItemVersionId = "draft-1", ContentType = "Page", Published = false, Latest = true };
        var handler = CreateByIdHandler(draft, "ViewContent");

        var result = await handler.ReadAsync(Resource(), new Dictionary<string, string> { ["contentItemVersionId"] = "draft-1" }, TestContext.Current.CancellationToken);

        Assert.Contains("not found", Text(result), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ContentById_APublishedItemTheCallerMayView_IsReturned()
    {
        var item = new ContentItem { ContentItemId = "item-1", ContentType = "Page", Published = true, Latest = true };
        var handler = CreateByIdHandler(item, "ViewContent");

        var result = await handler.ReadAsync(Resource(), new Dictionary<string, string> { ["contentItemId"] = "item-1" }, TestContext.Current.CancellationToken);

        Assert.Contains("item-1", Text(result));
        Assert.DoesNotContain("not found", Text(result), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("abc")]
    [InlineData("100000")]
    public async Task ContentByType_RefusesAPageOutOfRange_WithoutQuerying(string page)
    {
        var session = new Mock<ISession>(MockBehavior.Strict);
        var handler = new ContentByTypeResourceTypeHandler(
            session.Object,
            Mock.Of<IAuthorizationService>(),
            new ServiceCollection().BuildServiceProvider(),
            Options.Create(new DocumentJsonSerializerOptions()),
            NullLogger<ContentByTypeResourceTypeHandler>.Instance);

        var result = await handler.ReadAsync(Resource(), new Dictionary<string, string> { ["contentType"] = "Page", ["page"] = page }, TestContext.Current.CancellationToken);

        Assert.Contains("page", Text(result), StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("Page?page=0")]
    [InlineData("Page?page=abc")]
    [InlineData("Page?page=100000")]
    [InlineData("Page?page=201")]
    [InlineData("Page?page=-1")]
    [InlineData("Page?page=")]
    [InlineData("Page?page=2&culture=fr")]
    [InlineData("Page?page=2?page=3")]
    public async Task ContentByType_RefusesAPageOutOfRangeInTheQuery_WithoutQuerying(string address)
    {
        // Arrange
        const string template = "content-type://r1/{contentType}";
        var session = new Mock<ISession>(MockBehavior.Strict);
        var handler = new ContentByTypeResourceTypeHandler(
            session.Object,
            Mock.Of<IAuthorizationService>(),
            new ServiceCollection().BuildServiceProvider(),
            Options.Create(new DocumentJsonSerializerOptions()),
            NullLogger<ContentByTypeResourceTypeHandler>.Instance);
        Assert.True(McpResourceUri.TryMatch(template, "content-type://r1/" + address, out var variables));

        // Act
        var result = await handler.ReadAsync(
            new McpResource { ItemId = "r1", Resource = new Resource { Uri = template, Name = "pages" } },
            variables,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("The page must be a number from 1 to 200.", Text(result));
    }

    private static ContentByIdResourceTypeHandler CreateByIdHandler(ContentItem item, params string[] granted)
    {
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(item.ContentItemId, It.IsAny<VersionOptions>())).ReturnsAsync(item.Published ? item : null);
        contentManager.Setup(manager => manager.GetVersionAsync(It.IsAny<string>())).ReturnsAsync(item);

        var authorizationService = new FakeAuthorizationService((permission, _) => granted.Contains(permission.Name));

        var services = new ServiceCollection()
            .AddCaller(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "caller")], "Api")))
            .BuildServiceProvider();

        return new ContentByIdResourceTypeHandler(
            contentManager.Object,
            authorizationService,
            services,
            Options.Create(new DocumentJsonSerializerOptions()),
            NullLogger<ContentByIdResourceTypeHandler>.Instance);
    }

    private static McpResource Resource()
        => new() { ItemId = "r1", Resource = new Resource { Uri = "content://item", Name = "item" } };

    private static string Text(ReadResourceResult result)
        => string.Concat(result.Contents.OfType<TextResourceContents>().Select(content => content.Text));
}
