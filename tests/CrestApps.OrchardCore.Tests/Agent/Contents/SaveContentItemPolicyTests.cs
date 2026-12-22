using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.Tests.AI.Access;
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
/// The rule of createOrUpdateContentItem checks the items nested in the payload: a caller who may save the page may still
/// not edit, create or pull in every item the payload nests in it.
/// </summary>
public sealed class SaveContentItemPolicyTests
{
    private static readonly JsonSerializerOptions _serializerOptions = new DocumentJsonSerializerOptions().SerializerOptions;

    private readonly Mock<IContentManager> _contentManager = new();

    /// <summary>
    /// The parts of a payload for the page that nest an item the caller may not edit.
    /// </summary>
    public static TheoryData<string, string> RefusedParts => new()
    {
        { "an existing item", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-other", "ContentType": "Quote" }] } """ },
        { "an existing item after allowed ones", """ "FlowPart": { "Widgets": [{ "ContentItemId": "paragraph-other", "ContentType": "Paragraph" }, { "ContentItemId": "quote-other", "ContentType": "Quote" }] } """ },
        { "an existing item without its type", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-other" }] } """ },
        { "names in another case", """ "flowpart": { "WIDGETS": [{ "contentitemid": "quote-other", "contenttype": "Quote" }] } """ },
        { "an ID in another case", """ "FlowPart": { "Widgets": [{ "ContentItemId": "QUOTE-OTHER", "ContentType": "Quote" }] } """ },
        { "the same part twice", """ "flowpart": { "Widgets": [] }, "FlowPart": { "Widgets": [{ "ContentItemId": "quote-other", "ContentType": "Quote" }] } """ },
        { "the same ID property twice", """ "FlowPart": { "Widgets": [{ "contentItemId": "quote-mine", "ContentItemId": "quote-other", "ContentType": "Quote" }] } """ },
        { "an existing item in a zone", """ "WidgetsListPart": { "Widgets": { "Footer": [{ "ContentItemId": "quote-zone", "ContentType": "Quote" }] } } """ },
        { "an existing item in an existing item", """ "FlowPart": { "Widgets": [{ "ContentItemId": "section-mine", "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "quote-deep", "ContentType": "Quote" }] } }] } """ },
        { "an existing item moved into a new item", """ "FlowPart": { "Widgets": [{ "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "quote-deep", "ContentType": "Quote" }] } }] } """ },
        { "an existing item in an item that claims a type without lists", """ "FlowPart": { "Widgets": [{ "ContentType": "Paragraph", "Columns": { "ContentItems": [{ "ContentItemId": "quote-deep", "ContentType": "Quote" }] } }] } """ },
        { "a forged owner", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-other", "ContentType": "Quote", "Owner": "user-1", "Author": "admin" }] } """ },
        { "a forged type", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-other", "ContentType": "Paragraph" }] } """ },
        { "an item of its own", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-standalone", "ContentType": "Quote" }] } """ },
        { "an item of its own after its ID in another case", """ "FlowPart": { "Widgets": [{ "ContentItemId": "QUOTE-STANDALONE", "ContentType": "Quote" }, { "ContentItemId": "quote-standalone" }] } """ },
        { "an item of its own with a forged type and owner", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-standalone", "ContentType": "Paragraph", "Owner": "user-1" }] } """ },
        { "an item of its own of a type that is not securable", """ "FlowPart": { "Widgets": [{ "ContentItemId": "article-other", "ContentType": "Article" }] } """ },
        { "an item nested in an item of its own", """ "FlowPart": { "Widgets": [{ "ContentItemId": "section-standalone", "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "quote-inside", "ContentType": "Quote" }] } }] } """ },
    };

    /// <summary>
    /// The parts of a payload for the page that nest only items the caller may save.
    /// </summary>
    public static TheoryData<string, string> AllowedParts => new()
    {
        { "no nested item", """ "TitlePart": { "Title": "About" } """ },
        { "an empty list", """ "FlowPart": { "Widgets": [] } """ },
        { "an existing item of the caller", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-mine", "ContentType": "Quote" }] } """ },
        { "an existing item of a type that is not securable", """ "FlowPart": { "Widgets": [{ "ContentItemId": "paragraph-other", "ContentType": "Paragraph" }] } """ },
        { "new items", """ "FlowPart": { "Widgets": [{ "ContentType": "Quote" }, { "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentType": "Quote" }] } }] } """ },
        { "an ID that does not exist", """ "FlowPart": { "Widgets": [{ "ContentItemId": "made-up", "ContentType": "Quote" }] } """ },
        { "an unknown type, which the tool refuses", """ "FlowPart": { "Widgets": [{ "ContentType": "Unknown" }] } """ },
        { "an item of its own of the caller", """ "FlowPart": { "Widgets": [{ "ContentItemId": "article-mine", "ContentType": "Article" }] } """ },
    };

    [Theory]
    [MemberData(nameof(RefusedParts))]
    public async Task APayload_ThatNestsAnItemTheCallerMayNotEdit_IsRefused(string scenario, string parts)
    {
        // Arrange
        using var services = CreateServices(MayEditPagesAndTheirOwn);

        // Act
        var decision = await DecideAsync(services, "\"ContentItemId\": \"page-1\"", parts);

        // Assert
        Assert.False(decision.IsAllowed, $"The call ran with {scenario}.");
        VerifyNoDraftIsMade();
    }

    [Theory]
    [MemberData(nameof(AllowedParts))]
    public async Task APayload_ThatNestsOnlyItemsTheCallerMaySave_IsAllowed(string scenario, string parts)
    {
        // Arrange
        using var services = CreateServices(MayEditPagesAndTheirOwn);

        // Act
        var decision = await DecideAsync(services, "\"ContentItemId\": \"page-1\"", parts);

        // Assert
        Assert.True(decision.IsAllowed, $"The call was refused with {scenario}.");
        VerifyNoDraftIsMade();
    }

    [Theory]
    [InlineData("\"ContentItemId\": \"page-1\"", """{ "ContentType": "Quote" }""")]
    [InlineData("\"ContentType\": \"Page\"", """{ "ContentType": "Quote" }""")]
    [InlineData("\"ContentType\": \"Page\"", """{ "contentType": "quote", "Owner": "other" }""")]
    [InlineData("\"ContentType\": \"Page\"", """{ "contentType": "Paragraph", "ContentType": "Quote" }""")]
    [InlineData("\"ContentType\": \"Page\"", """{ "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentType": "Quote" }] } }""")]
    [InlineData("\"ContentItemId\": \"page-1\"", """{ "ContentItemId": "paragraph-other", "ContentType": "Quote" }""")]
    public async Task ANewNestedItem_OfASecurableTypeTheCallerMayNotCreate_IsRefused(string page, string nestedItem)
    {
        // Arrange
        using var services = CreateServices((_, item) => item.ContentType != "Quote");

        // Act
        var decision = await DecideAsync(services, page, $$""" "FlowPart": { "Widgets": [{{nestedItem}}] } """);

        // Assert
        Assert.False(decision.IsAllowed);

        var (permission, resource) = Assert.Single(Checks(services), check => check.Resource is ContentItem { ContentType: "Quote" });
        var checkedItem = Assert.IsType<ContentItem>(resource);

        Assert.Equal("EditContent", permission);
        Assert.Equal(AgentToolTestContext.UserId, checkedItem.Owner);
        Assert.Null(checkedItem.ContentItemId);
        VerifyNoDraftIsMade();
    }

    [Fact]
    public async Task ANewNestedItem_IsFoundAtAnyDepth()
    {
        // Arrange
        using var services = CreateServices((_, item) => item.ContentType != "Quote");
        var nestedItem = """{ "ContentType": "Quote" }""";

        for (var depth = 0; depth < 12; depth++)
        {
            nestedItem = $$"""{ "ContentType": "Section", "Columns": { "ContentItems": [{{nestedItem}}] } }""";
        }

        // Act
        var decision = await DecideAsync(services, "\"ContentType\": \"Page\"", $$""" "FlowPart": { "Widgets": [{{nestedItem}}] } """);

        // Assert
        Assert.False(decision.IsAllowed);
    }

    [Theory]
    [InlineData(true, "EditContent")]
    [InlineData(false, "EditContent,PublishContent")]
    public async Task AnExistingNestedItem_IsCheckedAsItIsStored_AndOnlyThePageNeedsThePermissionToPublish(bool isDraft, string pagePermissions)
    {
        // Arrange
        using var services = CreateServices((_, _) => true);

        // Act
        var decision = await DecideAsync(
            services,
            "\"ContentItemId\": \"page-1\"",
            """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-other", "ContentType": "Quote", "Owner": "user-1" }] } """,
            isDraft);

        // Assert
        Assert.True(decision.IsAllowed);

        var checks = Checks(services).ToLookup(check => ((ContentItem)check.Resource).ContentItemId);

        Assert.Equal(pagePermissions.Split(','), checks["page-1"].Select(check => check.Permission));

        var (permission, resource) = Assert.Single(checks["quote-other"]);
        var checkedItem = Assert.IsType<ContentItem>(resource);

        Assert.Equal("EditContent", permission);
        Assert.Equal("other", checkedItem.Owner);
        Assert.Equal("Quote", checkedItem.ContentType);
        VerifyNoDraftIsMade();
    }

    [Fact]
    public async Task TheRefusal_IsTheSame_WhetherOrNotTheNestedItemExists()
    {
        // Arrange
        using var services = CreateServices((_, item) => item.ContentType != "Quote");

        // Act
        var existing = await DecideAsync(services, "\"ContentItemId\": \"page-1\"", """ "FlowPart": { "Widgets": [{ "ContentItemId": "quote-standalone", "ContentType": "Quote" }] } """);
        var missing = await DecideAsync(services, "\"ContentItemId\": \"page-1\"", """ "FlowPart": { "Widgets": [{ "ContentItemId": "made-up", "ContentType": "Quote" }] } """);

        // Assert
        Assert.False(existing.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.Equal(missing.Reason, existing.Reason);
    }

    // The caller may edit every page, and elsewhere only their own items.
    private static bool MayEditPagesAndTheirOwn(Permission permission, ContentItem item)
        => item.ContentType == "Page" || item.Owner == AgentToolTestContext.UserId;

    private static async Task<AIToolAccessDecision> DecideAsync(IServiceProvider services, string page, string parts, bool isDraft = true)
    {
        return await AIToolAccessTestServices.DecideAsync(CreateOrUpdateContentTool.TheName, services, new()
        {
            ["contentItem"] = $"{{ {page}, {parts} }}",
            ["isDraft"] = isDraft,
        });
    }

    private static List<(string Permission, object Resource)> Checks(IServiceProvider services)
        => services.GetRequiredService<FakeAuthorizationService>().Checks;

    // Asking for a required draft already queues a new version to be saved.
    private void VerifyNoDraftIsMade()
        => _contentManager.Verify(manager => manager.GetAsync(It.IsAny<string>(), VersionOptions.DraftRequired), Times.Never);

    private ServiceProvider CreateServices(Func<Permission, ContentItem, bool> authorize)
    {
        var definitions = new[]
        {
            new ContentTypeDefinitionBuilder().WithName("Page").WithPart("TitlePart").WithPart("FlowPart").WithPart("WidgetsListPart").Build(),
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
            """);

        foreach (var contentItem in contentItems.Deserialize<ContentItem[]>(_serializerOptions))
        {
            _contentManager
                .Setup(manager => manager.GetAsync(contentItem.ContentItemId, VersionOptions.Latest))
                .ReturnsAsync(contentItem);
        }

        var services = AgentToolTestContext.CreateServices(authorize: (permission, resource) => authorize(permission, Assert.IsType<ContentItem>(resource)));

        services.AddSingleton(_contentManager.Object);
        services.AddSingleton(definitionManager.Object);

        return services.BuildServiceProvider();
    }
}
