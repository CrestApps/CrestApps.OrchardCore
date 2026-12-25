using System.Linq.Expressions;
using System.Text;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Mcp;
using CrestApps.OrchardCore.AI.Mcp.Handlers;
using CrestApps.OrchardCore.Tests.Agent;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.FileStorage;
using OrchardCore.Json;
using OrchardCore.Media;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using YesSql;

namespace CrestApps.OrchardCore.Tests.Mcp;

/// <summary>
/// An MCP resource of content or media gives its caller only what they may see: a client chooses the ID, the type or the
/// path, so each item and each file is checked, and one the caller may not see reads as one that does not exist.
/// </summary>
public sealed class McpContentAndMediaResourceAccessTests
{
    private readonly ContentItem _published = new() { ContentItemId = "item-1", ContentItemVersionId = "v1", ContentType = "Article", DisplayText = "Public title", Published = true };

    private readonly ContentItem _draft = new() { ContentItemId = "item-1", ContentItemVersionId = "v2", ContentType = "Article", DisplayText = "Draft title", Latest = true };

    [Fact]
    public void TheContentResources_AreRegisteredWithTheContentsFeature()
    {
        // Act: "OrchardCore.ContentManagement" is a library, not a feature, so nothing was ever registered.
        var features = RequireFeaturesAttribute.GetRequiredFeatureNamesForType(typeof(McpContentResourceStartup));

        // Assert
        Assert.Equal(["OrchardCore.Contents"], features);
    }

    [Fact]
    public async Task AContentItem_TheCallerMayNotView_ReadsAsOneThatDoesNotExist()
    {
        // Arrange
        using var services = CreateServices((_, _) => false);

        // Act
        var refused = await ReadItemAsync(services, "contentItemId", "item-1");
        var missing = await ReadItemAsync(services, "contentItemId", "nothing");

        // Assert
        Assert.Equal("Content item not found: 'item-1'", refused);
        Assert.Equal("Content item not found: 'nothing'", missing);
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("PreviewContent", true)]
    [InlineData("EditContent", true)]
    public async Task AVersionThatIsNotPublished_NeedsMoreThanViewContent(string held, bool expected)
    {
        // Arrange
        using var services = CreateServices((permission, _) => permission.Name == "ViewContent" || permission.Name == held);

        // Act
        var published = await ReadItemAsync(services, "contentItemId", "item-1");
        var draft = await ReadItemAsync(services, "contentItemVersionId", "v2");

        // Assert
        Assert.Contains("Public title", published, StringComparison.Ordinal);
        Assert.Equal(expected, draft.Contains("Draft title", StringComparison.Ordinal));
        Assert.Equal(!expected, draft == "Content item not found: version 'v2'");
    }

    [Fact]
    public async Task ADraft_NeedsViewContentToo()
    {
        // Arrange
        using var services = CreateServices((permission, _) => permission.Name != "ViewContent");

        // Act & Assert
        Assert.Equal("Content item not found: version 'v2'", await ReadItemAsync(services, "contentItemVersionId", "v2"));
    }

    [Fact]
    public async Task TheItemsOfAType_LeaveOutThoseTheCallerMayNotView()
    {
        // Arrange
        var hidden = new ContentItem { ContentItemId = "item-2", ContentItemVersionId = "v3", ContentType = "Article", DisplayText = "Hidden title", Published = true };
        using var services = CreateServices((permission, resource) => permission.Name == "ViewContent" && !ReferenceEquals(resource, hidden));

        var typed = new Mock<IQuery<ContentItem, ContentItemIndex>>();
        typed.Setup(query => query.Where(It.IsAny<Expression<Func<ContentItemIndex, bool>>>())).Returns(typed.Object);
        typed.Setup(query => query.OrderByDescending(It.IsAny<Expression<Func<ContentItemIndex, object>>>())).Returns(typed.Object);
        typed.Setup(query => query.ThenBy(It.IsAny<Expression<Func<ContentItemIndex, object>>>())).Returns(typed.Object);
        typed.Setup(query => query.Skip(It.IsAny<int>())).Returns(typed.Object);
        typed.Setup(query => query.Take(It.IsAny<int>())).Returns(typed.Object);
        typed.Setup(query => query.ListAsync(It.IsAny<CancellationToken>())).ReturnsAsync([_published, hidden]);

        var items = new Mock<IQuery<ContentItem>>();
        items.Setup(query => query.With<ContentItemIndex>()).Returns(typed.Object);

        var all = new Mock<IQuery>();
        all.Setup(query => query.For<ContentItem>(It.IsAny<bool>())).Returns(items.Object);

        var session = new Mock<ISession>();
        session.Setup(value => value.Query(It.IsAny<string>())).Returns(all.Object);

        var handler = new ContentByTypeResourceTypeHandler(
            session.Object,
            services.GetRequiredService<IAuthorizationService>(),
            services,
            Options.Create(new DocumentJsonSerializerOptions()),
            NullLogger<ContentByTypeResourceTypeHandler>.Instance);

        // Act
        var text = Text(await handler.ReadAsync(Resource("content-type"), new Dictionary<string, string> { ["contentType"] = "Article" }, TestContext.Current.CancellationToken));

        // Assert
        Assert.Contains("Public title", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Hidden title", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheCaller_IsTheOneTheRequestRunsAs()
    {
        // Arrange
        var authorization = new Mock<IAuthorizationService>();
        using var services = CreateServices((_, _) => true, collection => collection.AddSingleton(authorization.Object));
        var caller = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity("Key"));
        services.GetRequiredService<IUserAccessor>().User = caller;
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((System.Security.Claims.ClaimsPrincipal user, object _, IEnumerable<IAuthorizationRequirement> _) => ReferenceEquals(user, caller) ? AuthorizationResult.Success() : AuthorizationResult.Failed());

        // Act & Assert
        Assert.Contains("Public title", await ReadItemAsync(services, "contentItemId", "item-1"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFile_TheCallerMayNotView_ReadsAsOneThatDoesNotExist()
    {
        // Arrange: Secure Media is on, and the caller may see the files of one folder.
        using var services = CreateServices((permission, resource) => permission.Name == "ViewMediaContent" && resource is string path && path.StartsWith("public/", StringComparison.Ordinal));
        var store = CreateMediaStore();

        // Act
        var allowed = await ReadFileAsync(services, store, "/public/menu.txt", secureMedia: true);
        var refused = await ReadFileAsync(services, store, "mediafields/Article/item-2/plan.txt", secureMedia: true);
        var missing = await ReadFileAsync(services, store, "public/nothing.txt", secureMedia: true);

        // Assert
        Assert.Equal("public/menu.txt", allowed);
        Assert.Equal("Media file not found: mediafields/Article/item-2/plan.txt", refused);
        Assert.Equal("Media file not found: public/nothing.txt", missing);
        store.Verify(files => files.GetFileStreamAsync("mediafields/Article/item-2/plan.txt"), Times.Never);
    }

    [Theory]
    [InlineData("public/../secret/plan.txt")]
    [InlineData("public\\..\\secret\\plan.txt")]
    [InlineData("secret./plan.txt")]
    [InlineData("secret /plan.txt")]
    [InlineData("secret::$INDEX_ALLOCATION/plan.txt")]
    public async Task APath_ThatCouldBeCheckedAsAnotherFile_IsNotRead(string path)
    {
        // Arrange
        using var services = CreateServices((_, _) => true);
        var store = CreateMediaStore();

        // Act
        var text = await ReadFileAsync(services, store, path, secureMedia: true);

        // Assert
        Assert.Equal($"Media file not found: {path}", text);
        store.Verify(files => files.GetFileInfoAsync(It.IsAny<string>()), Times.Never);
        store.Verify(files => files.GetFileStreamAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task WithoutSecureMedia_AFileIsReadAsItsPublicAddressServesIt()
    {
        // Arrange
        using var services = CreateServices((_, _) => false);

        // Act & Assert
        Assert.Equal("public/menu.txt", await ReadFileAsync(services, CreateMediaStore(), "public/menu.txt", secureMedia: false));
    }

    private static ServiceProvider CreateServices(Func<Permission, object, bool> authorize, Action<IServiceCollection> configure = null)
    {
        var services = AgentToolTestContext.CreateServices(authorize: authorize);
        configure?.Invoke(services);

        return services.BuildServiceProvider();
    }

    private async Task<string> ReadItemAsync(IServiceProvider services, string variable, string value)
    {
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync("item-1", It.IsAny<VersionOptions>())).ReturnsAsync(_published);
        contentManager.Setup(manager => manager.GetVersionAsync("v2")).ReturnsAsync(_draft);

        var handler = new ContentByIdResourceTypeHandler(
            contentManager.Object,
            services.GetRequiredService<IAuthorizationService>(),
            services,
            Options.Create(new DocumentJsonSerializerOptions()),
            NullLogger<ContentByIdResourceTypeHandler>.Instance);

        return Text(await handler.ReadAsync(Resource("content-item"), new Dictionary<string, string> { [variable] = value }, TestContext.Current.CancellationToken));
    }

    private static async Task<string> ReadFileAsync(IServiceProvider services, Mock<IMediaFileStore> store, string path, bool secureMedia)
    {
        var permissions = new Mock<IPermissionService>();
        permissions
            .Setup(service => service.FindByNameAsync("ViewMediaContent"))
            .Returns(() => new ValueTask<Permission>(secureMedia ? new Permission("ViewMediaContent") : null));

        var handler = new MediaResourceTypeHandler(
            store.Object,
            services.GetRequiredService<IAuthorizationService>(),
            permissions.Object,
            services,
            NullLogger<MediaResourceTypeHandler>.Instance);

        return Text(await handler.ReadAsync(Resource("media"), new Dictionary<string, string> { ["path"] = path }, TestContext.Current.CancellationToken));
    }

    // Each file holds its own path.
    private static Mock<IMediaFileStore> CreateMediaStore()
    {
        var store = new Mock<IMediaFileStore>();

        foreach (var path in new[] { "public/menu.txt", "mediafields/Article/item-2/plan.txt", "secret/plan.txt" })
        {
            var entry = new Mock<IFileStoreEntry>();
            entry.SetupGet(file => file.Path).Returns(path);
            entry.SetupGet(file => file.Length).Returns(path.Length);

            store.Setup(files => files.GetFileInfoAsync(path)).ReturnsAsync(entry.Object);
            store.Setup(files => files.GetFileStreamAsync(path)).ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes(path)));
        }

        return store;
    }

    private static McpResource Resource(string type)
        => new()
        {
            ItemId = "resource-1",
            Source = type,
            Resource = new Resource { Name = "Resource", Uri = $"{type}://resource-1" },
        };

    private static string Text(ReadResourceResult result)
        => Assert.IsType<TextResourceContents>(Assert.Single(result.Contents)).Text;
}
