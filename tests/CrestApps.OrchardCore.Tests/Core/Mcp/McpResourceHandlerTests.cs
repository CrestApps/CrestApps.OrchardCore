using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Mcp.Core;
using CrestApps.OrchardCore.AI.Mcp.Drivers;
using CrestApps.OrchardCore.AI.Mcp.Handlers;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Core.Mcp;

public sealed class McpResourceHandlerTests
{
    [Theory]
    [InlineData("file", "abc123", "docs/{fileName}", "file://abc123/docs/{fileName}")]
    [InlineData("content-item", "xyz", "{contentItemId}", "content-item://xyz/{contentItemId}")]
    [InlineData("recipe-schema", "abc", "", "recipe-schema://abc")]
    [InlineData("recipe-schema", "abc", null, "recipe-schema://abc")]
    [InlineData("file", "id1", "/leading-slash/path", "file://id1/leading-slash/path")]
    public void BuildUri_ConstructsCorrectUri(string source, string itemId, string path, string expected)
    {
        var result = McpResourceHandler.BuildUri(source, itemId, path);

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("file://abc123/docs/{fileName}", "file", "abc123", "docs/{fileName}")]
    [InlineData("content-item://xyz/{contentItemId}", "content-item", "xyz", "{contentItemId}")]
    [InlineData("recipe-schema://abc", "recipe-schema", "abc", "")]
    [InlineData("file://abc123/deep/nested/path", "file", "abc123", "deep/nested/path")]
    public void ExtractPath_ReturnsCorrectPath(string uri, string source, string itemId, string expectedPath)
    {
        var result = McpResourceHandler.ExtractPath(uri, source, itemId);

        Assert.Equal(expectedPath, result);
    }

    [Fact]
    public void ExtractPath_WithMismatchedPrefix_ReturnsFullUri()
    {
        var result = McpResourceHandler.ExtractPath("other://xyz/path", "file", "abc123");

        Assert.Equal("other://xyz/path", result);
    }

    /// <summary>
    /// The MCP settings list the exposed resources by id. A resource whose name or URI is another resource's id would be
    /// exposed with it, by someone who may edit resources but not those settings.
    /// </summary>
    [Theory]
    [InlineData("exposed", null, false)]
    [InlineData(" EXPOSED ", null, false)]
    [InlineData("Notes", "exposed", false)]
    [InlineData("4c0e5gq2f1a6j8w9x7y3z4t5r6", null, false)]
    [InlineData("Notes", "file://own/notes.txt", true)]
    [InlineData("own", null, true)]
    public async Task ANameOrUri_CantBeTheIdOfAnotherResource(string name, string uri, bool valid)
    {
        // Arrange
        var catalog = new InMemoryCatalog<McpResource>();
        catalog.Entries.Add(new McpResource { ItemId = "exposed", Source = "file", Resource = new Resource { Name = "Prices", Uri = "file://exposed/prices.txt" } });
        var handler = new McpResourceHandler(
            catalog,
            new HttpContextAccessor(),
            Mock.Of<IClock>(),
            new EphemeralDataProtectionProvider(),
            Options.Create(new McpResourceSecretOptions()),
            NullLogger<McpResourceHandler>.Instance,
            new PassThroughStringLocalizer<McpResourceHandler>());
        var context = new ValidatingContext<McpResource>(new McpResource
        {
            ItemId = "own",
            Source = "file",
            DisplayText = "Notes",
            Resource = new Resource { Name = name, Uri = uri ?? "file://own/notes.txt" },
        });

        // Act
        await handler.ValidatingAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(valid, context.Result.Succeeded);
    }

    /// <summary>
    /// The admin editor saves without the handler's validation, so it has to ask by itself.
    /// </summary>
    [Theory]
    [InlineData("exposed", false)]
    [InlineData("4c0e5gq2f1a6j8w9x7y3z4t5r6", false)]
    [InlineData("Notes", true)]
    [InlineData("own", true)]
    public async Task TheEditor_RefusesTheIdOfAnotherResourceAsAName(string name, bool valid)
    {
        // Arrange
        var catalog = new InMemoryCatalog<McpResource>();
        catalog.Entries.Add(new McpResource { ItemId = "exposed", Source = "file", Resource = new Resource { Name = "Prices", Uri = "file://exposed/prices.txt" } });
        var driver = new McpResourceDisplayDriver(catalog, Options.Create(new McpOptions()), new PassThroughStringLocalizer<McpResourceDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new McpResourceFieldsViewModel { DisplayText = "Notes", Name = name, Path = "notes.txt" }, isNew: true);

        // Act
        await driver.UpdateAsync(new McpResource { ItemId = "own", Source = "file" }, context);

        // Assert
        Assert.Equal(valid, context.Updater.ModelState.IsValid);
    }
}
