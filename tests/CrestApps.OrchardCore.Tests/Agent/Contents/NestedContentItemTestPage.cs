using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Json;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.Agent.Contents;

/// <summary>
/// The stored content items that the tests of the nested item rules share: a page of another user with nested items of the
/// caller and of that other user, and content items of their own.
/// </summary>
internal static class NestedContentItemTestPage
{
    /// <summary>
    /// The ID of the page.
    /// </summary>
    public const string Id = "page-1";

    private static readonly JsonSerializerOptions _serializerOptions = new DocumentJsonSerializerOptions().SerializerOptions;

    /// <summary>
    /// Creates the services of a call to a tool that writes nested content items.
    /// </summary>
    /// <param name="contentManager">The content manager, which gets the stored items.</param>
    /// <param name="authorize">The rule that grants or refuses a permission on a content item.</param>
    /// <returns>The services.</returns>
    public static ServiceProvider CreateServices(Mock<IContentManager> contentManager, Func<Permission, ContentItem, bool> authorize)
    {
        var definitions = new[]
        {
            new ContentTypeDefinitionBuilder().WithName("Page").WithPart("TitlePart").WithPart("FlowPart")
                .WithPart("WidgetsListPart", part => part.WithSettings(new WidgetsListPartSettings { Zones = ["Header", "Footer"] }))
                .Build(),
            new ContentTypeDefinitionBuilder().WithName("Article").WithPart("TitlePart").Build(),
            new ContentTypeDefinitionBuilder().WithName("Paragraph").Stereotype("Widget").Build(),
            new ContentTypeDefinitionBuilder().WithName("Quote").Stereotype("Widget").Securable().Build(),
            new ContentTypeDefinitionBuilder().WithName("Section").Stereotype("Widget").Securable().WithPart("Columns", "BagPart").Build(),
        };

        var definitionManager = new Mock<IContentDefinitionManager>();
        definitionManager
            .Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>()))
            .ReturnsAsync((string name) => definitions.FirstOrDefault(definition => string.Equals(definition.Name, name, StringComparison.OrdinalIgnoreCase)));

        var contentItems = JsonNode.Parse(
            """
            [
              {
                "ContentItemId": "page-1",
                "ContentType": "Page",
                "Owner": "other",
                "FlowPart": {
                  "Widgets": [
                    { "ContentItemId": "paragraph-other", "ContentType": "Paragraph", "Owner": "other" },
                    { "ContentItemId": "quote-mine", "ContentType": "Quote", "Owner": "user-1" },
                    { "ContentItemId": "quote-other", "ContentType": "Quote", "Owner": "other" },
                    {
                      "ContentItemId": "section-mine",
                      "ContentType": "Section",
                      "Owner": "user-1",
                      "Columns": {
                        "ContentItems": [{ "ContentItemId": "quote-deep", "ContentType": "Quote", "Owner": "other" }]
                      }
                    },
                    {
                      "ContentItemId": "section-other",
                      "ContentType": "Section",
                      "Owner": "other",
                      "Columns": {
                        "ContentItems": [{ "ContentItemId": "quote-held", "ContentType": "Quote", "Owner": "user-1" }]
                      }
                    }
                  ]
                },
                "WidgetsListPart": {
                  "Widgets": {
                    "Footer": [{ "ContentItemId": "quote-zone", "ContentType": "Quote", "Owner": "other" }]
                  }
                }
              },
              { "ContentItemId": "article-mine", "ContentType": "Article", "Owner": "user-1" },
              { "ContentItemId": "article-other", "ContentType": "Article", "Owner": "other" },
              { "ContentItemId": "quote-standalone", "ContentType": "Quote", "Owner": "other" },
              {
                "ContentItemId": "section-standalone",
                "ContentType": "Section",
                "Owner": "user-1",
                "Columns": {
                  "ContentItems": [{ "ContentItemId": "quote-inside", "ContentType": "Quote", "Owner": "other" }]
                }
              }
            ]
            """).Deserialize<ContentItem[]>(_serializerOptions);

        // SQL Server ignores the spaces at the end of a text it compares, so an ID with a space there finds the item too.
        contentManager
            .Setup(manager => manager.GetAsync(It.IsAny<string>(), VersionOptions.Latest))
            .ReturnsAsync((string contentItemId, VersionOptions _) => contentItems.FirstOrDefault(contentItem => contentItem.ContentItemId == contentItemId?.TrimEnd(' ')));

        contentManager
            .Setup(manager => manager.GetAsync(It.IsAny<IEnumerable<string>>(), VersionOptions.Latest))
            .ReturnsAsync((IEnumerable<string> contentItemIds, VersionOptions _) => contentItems.Where(contentItem => contentItemIds.Any(contentItemId => contentItem.ContentItemId == contentItemId?.TrimEnd(' '))).ToList());

        var services = AgentToolTestContext.CreateServices(authorize: (permission, resource) => authorize(permission, Assert.IsType<ContentItem>(resource)));

        services.AddSingleton(contentManager.Object);
        services.AddSingleton(definitionManager.Object);

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// Lets the caller do anything with every page, and elsewhere only with their own items.
    /// </summary>
    /// <param name="permission">The permission.</param>
    /// <param name="item">The content item.</param>
    /// <returns>Whether the permission is granted.</returns>
    public static bool MayChangePagesAndTheirOwn(Permission permission, ContentItem item)
        => item.ContentType == "Page" || item.Owner == AgentToolTestContext.UserId;

    // The settings of the Widgets module, which are stored under the name of the class.
    private sealed class WidgetsListPartSettings
    {
        public string[] Zones { get; set; }
    }
}
