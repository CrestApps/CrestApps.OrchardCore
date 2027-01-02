using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Flows.Models;
using OrchardCore.Json;

namespace CrestApps.OrchardCore.Tests.Agent.Contents;

public sealed class ContentItemPreparationServiceTests
{
    [Fact]
    public async Task PrepareAsync_WhenRecipeContainedPartSchemasAreAvailable_ShouldInitializeNestedItemsRecursively()
    {
        // Arrange
        var landingPage = CreateContentTypeDefinition(
            "LandingPage",
            ("Body", "FlowPart"));
        var heroWidget = CreateContentTypeDefinition(
            "HeroWidget",
            ("Items", "BagPart"));
        var promoBlock = CreateContentTypeDefinition("PromoBlock");
        var contentManager = CreateContentManager(new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase)
        {
            ["LandingPage"] = new()
            {
                ContentType = "LandingPage",
            },
            ["HeroWidget"] = new()
            {
                ContentType = "HeroWidget",
                Content =
                {
                    ["HeroPart"] = new JsonObject
                    {
                        ["Alignment"] = "Center",
                    },
                },
            },
            ["PromoBlock"] = new()
            {
                ContentType = "PromoBlock",
                Content =
                {
                    ["PromoPart"] = new JsonObject
                    {
                        ["Style"] = "Primary",
                    },
                },
            },
        });
        var service = new ContentItemPreparationService(
            contentManager.Object,
            CreateContentDefinitionManager(landingPage, heroWidget, promoBlock).Object,
            [new FlowPartSchema(), new BagPartSchema()],
            Options.Create(new DocumentJsonSerializerOptions()));
        var inputNode = JsonNode.Parse(
            """
            {
              "ContentType": "LandingPage",
              "Body": {
                "Widgets": [
                  {
                    "ContentType": "HeroWidget",
                    "HeroPart": {
                      "Title": "Welcome"
                    },
                    "Items": {
                      "ContentItems": [
                        {
                          "ContentType": "PromoBlock",
                          "PromoPart": {
                            "Text": "Buy now"
                          }
                        }
                      ]
                    }
                  }
                ]
              }
            }
            """) as JsonObject;

        Assert.NotNull(inputNode);

        // Act
        var prepared = await service.PrepareAsync(
            landingPage,
            inputNode,
            cancellationToken: TestContext.Current.CancellationToken);
        var preparedNode = JsonSerializer.SerializeToNode(
            prepared,
            new DocumentJsonSerializerOptions().SerializerOptions) as JsonObject;

        // Assert
        Assert.NotNull(preparedNode);

        contentManager.Verify(x => x.NewAsync("LandingPage"), Times.Once);
        contentManager.Verify(x => x.NewAsync("HeroWidget"), Times.Once);
        contentManager.Verify(x => x.NewAsync("PromoBlock"), Times.Once);

        var bodyPart = Assert.IsType<JsonObject>(preparedNode["Body"]);
        var widgets = Assert.IsType<JsonArray>(bodyPart["Widgets"]);
        var heroWidgetNode = Assert.IsType<JsonObject>(widgets[0]);
        var heroPart = Assert.IsType<JsonObject>(heroWidgetNode["HeroPart"]);

        Assert.Equal("Center", heroPart["Alignment"]?.GetValue<string>());
        Assert.Equal("Welcome", heroPart["Title"]?.GetValue<string>());

        var itemsPart = Assert.IsType<JsonObject>(heroWidgetNode["Items"]);
        var nestedItems = Assert.IsType<JsonArray>(itemsPart["ContentItems"]);
        var promoBlockNode = Assert.IsType<JsonObject>(nestedItems[0]);
        var promoPart = Assert.IsType<JsonObject>(promoBlockNode["PromoPart"]);

        Assert.Equal("Primary", promoPart["Style"]?.GetValue<string>());
        Assert.Equal("Buy now", promoPart["Text"]?.GetValue<string>());
    }

    [Fact]
    public async Task PrepareAsync_WhenRecipeContainedPartSchemasAreUnavailable_ShouldFallbackToKnownContainerShapes()
    {
        // Arrange
        var page = CreateContentTypeDefinition(
            "Page",
            ("ContactMethods", "BagPart"));
        var emailAddress = CreateContentTypeDefinition("EmailAddress");
        var contentManager = CreateContentManager(new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase)
        {
            ["Page"] = new()
            {
                ContentType = "Page",
            },
            ["EmailAddress"] = new()
            {
                ContentType = "EmailAddress",
                Content =
                {
                    ["EmailInfoPart"] = new JsonObject
                    {
                        ["IsPrimary"] = true,
                    },
                },
            },
        });
        var service = new ContentItemPreparationService(
            contentManager.Object,
            CreateContentDefinitionManager(page, emailAddress).Object,
            [],
            Options.Create(new DocumentJsonSerializerOptions()));
        var inputNode = JsonNode.Parse(
            """
            {
              "ContentType": "Page",
              "ContactMethods": {
                "ContentItems": [
                  {
                    "ContentType": "EmailAddress",
                    "EmailInfoPart": {
                      "Address": "test@example.com"
                    }
                  }
                ]
              }
            }
            """) as JsonObject;

        Assert.NotNull(inputNode);

        // Act
        var prepared = await service.PrepareAsync(
            page,
            inputNode,
            cancellationToken: TestContext.Current.CancellationToken);
        var preparedNode = JsonSerializer.SerializeToNode(
            prepared,
            new DocumentJsonSerializerOptions().SerializerOptions) as JsonObject;

        // Assert
        Assert.NotNull(preparedNode);

        contentManager.Verify(x => x.NewAsync("Page"), Times.Once);
        contentManager.Verify(x => x.NewAsync("EmailAddress"), Times.Once);

        var contactMethods = Assert.IsType<JsonObject>(preparedNode["ContactMethods"]);
        var contentItems = Assert.IsType<JsonArray>(contactMethods["ContentItems"]);
        var emailAddressNode = Assert.IsType<JsonObject>(contentItems[0]);
        var emailInfoPart = Assert.IsType<JsonObject>(emailAddressNode["EmailInfoPart"]);

        Assert.True(emailInfoPart["IsPrimary"]?.GetValue<bool>());
        Assert.Equal("test@example.com", emailInfoPart["Address"]?.GetValue<string>());
    }

    [Fact]
    public async Task PrepareAsync_WhenContainedSchemaDefinitionExists_ShouldPreferItOverFallbackContainerProperties()
    {
        // Arrange
        var page = CreateContentTypeDefinition(
            "Page",
            ("ContactMethods", "BagPart"));
        var schemaEmail = CreateContentTypeDefinition("SchemaEmail");
        var fallbackEmail = CreateContentTypeDefinition("FallbackEmail");
        var contentManager = CreateContentManager(new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase)
        {
            ["Page"] = new()
            {
                ContentType = "Page",
            },
            ["SchemaEmail"] = new()
            {
                ContentType = "SchemaEmail",
                Content =
                {
                    ["EmailInfoPart"] = new JsonObject
                    {
                        ["Source"] = "Schema",
                    },
                },
            },
            ["FallbackEmail"] = new()
            {
                ContentType = "FallbackEmail",
                Content =
                {
                    ["EmailInfoPart"] = new JsonObject
                    {
                        ["Source"] = "Fallback",
                    },
                },
            },
        });
        var service = new ContentItemPreparationService(
            contentManager.Object,
            CreateContentDefinitionManager(page, schemaEmail, fallbackEmail).Object,
            [new TestContainedContentPartSchemaDefinition("BagPart", "NestedItems")],
            Options.Create(new DocumentJsonSerializerOptions()));
        var inputNode = JsonNode.Parse(
            """
            {
              "ContentType": "Page",
              "ContactMethods": {
                "NestedItems": [
                  {
                    "ContentType": "SchemaEmail",
                    "EmailInfoPart": {
                      "Address": "schema@example.com"
                    }
                  }
                ],
                "ContentItems": [
                  {
                    "ContentType": "FallbackEmail",
                    "EmailInfoPart": {
                      "Address": "fallback@example.com"
                    }
                  }
                ]
              }
            }
            """) as JsonObject;

        Assert.NotNull(inputNode);

        // Act
        var prepared = await service.PrepareAsync(
            page,
            inputNode,
            cancellationToken: TestContext.Current.CancellationToken);
        var preparedNode = JsonSerializer.SerializeToNode(
            prepared,
            new DocumentJsonSerializerOptions().SerializerOptions) as JsonObject;

        // Assert
        Assert.NotNull(preparedNode);

        contentManager.Verify(x => x.NewAsync("Page"), Times.Once);
        contentManager.Verify(x => x.NewAsync("SchemaEmail"), Times.Once);
        contentManager.Verify(x => x.NewAsync("FallbackEmail"), Times.Never);

        var contactMethods = Assert.IsType<JsonObject>(preparedNode["ContactMethods"]);
        var nestedItems = Assert.IsType<JsonArray>(contactMethods["NestedItems"]);
        var schemaEmailNode = Assert.IsType<JsonObject>(nestedItems[0]);
        var schemaEmailPart = Assert.IsType<JsonObject>(schemaEmailNode["EmailInfoPart"]);

        Assert.Equal("Schema", schemaEmailPart["Source"]?.GetValue<string>());
        Assert.Equal("schema@example.com", schemaEmailPart["Address"]?.GetValue<string>());

        var contentItems = Assert.IsType<JsonArray>(contactMethods["ContentItems"]);
        var fallbackEmailNode = Assert.IsType<JsonObject>(contentItems[0]);
        var fallbackEmailPart = Assert.IsType<JsonObject>(fallbackEmailNode["EmailInfoPart"]);

        Assert.Null(fallbackEmailPart["Source"]);
        Assert.Equal("fallback@example.com", fallbackEmailPart["Address"]?.GetValue<string>());
    }

    [Fact]
    public async Task PrepareAsync_WhenBagPartSchemaIsRegistered_ShouldUseItsContentItemsProperty()
    {
        // Arrange
        var page = CreateContentTypeDefinition(
            "Page",
            ("ContactMethods", "BagPart"));
        var bagEmail = CreateContentTypeDefinition("BagEmail");
        var widgetEmail = CreateContentTypeDefinition("WidgetEmail");
        var contentManager = CreateContentManager(new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase)
        {
            ["Page"] = new()
            {
                ContentType = "Page",
            },
            ["BagEmail"] = new()
            {
                ContentType = "BagEmail",
                Content =
                {
                    ["EmailInfoPart"] = new JsonObject
                    {
                        ["Source"] = "BagPartSchema",
                    },
                },
            },
            ["WidgetEmail"] = new()
            {
                ContentType = "WidgetEmail",
                Content =
                {
                    ["EmailInfoPart"] = new JsonObject
                    {
                        ["Source"] = "WidgetsFallback",
                    },
                },
            },
        });
        var service = new ContentItemPreparationService(
            contentManager.Object,
            CreateContentDefinitionManager(page, bagEmail, widgetEmail).Object,
            [new BagPartSchema()],
            Options.Create(new DocumentJsonSerializerOptions()));
        var inputNode = JsonNode.Parse(
            """
            {
              "ContentType": "Page",
              "ContactMethods": {
                "ContentItems": [
                  {
                    "ContentType": "BagEmail",
                    "EmailInfoPart": {
                      "Address": "bag@example.com"
                    }
                  }
                ],
                "Widgets": [
                  {
                    "ContentType": "WidgetEmail",
                    "EmailInfoPart": {
                      "Address": "widget@example.com"
                    }
                  }
                ]
              }
            }
            """) as JsonObject;

        Assert.NotNull(inputNode);

        // Act
        var prepared = await service.PrepareAsync(
            page,
            inputNode,
            cancellationToken: TestContext.Current.CancellationToken);
        var preparedNode = JsonSerializer.SerializeToNode(
            prepared,
            new DocumentJsonSerializerOptions().SerializerOptions) as JsonObject;

        // Assert
        Assert.NotNull(preparedNode);

        contentManager.Verify(x => x.NewAsync("Page"), Times.Once);
        contentManager.Verify(x => x.NewAsync("BagEmail"), Times.Once);
        contentManager.Verify(x => x.NewAsync("WidgetEmail"), Times.Never);

        var contactMethods = Assert.IsType<JsonObject>(preparedNode["ContactMethods"]);
        var contentItems = Assert.IsType<JsonArray>(contactMethods["ContentItems"]);
        var bagEmailNode = Assert.IsType<JsonObject>(contentItems[0]);
        var bagEmailPart = Assert.IsType<JsonObject>(bagEmailNode["EmailInfoPart"]);

        Assert.Equal("BagPartSchema", bagEmailPart["Source"]?.GetValue<string>());
        Assert.Equal("bag@example.com", bagEmailPart["Address"]?.GetValue<string>());

        var widgets = Assert.IsType<JsonArray>(contactMethods["Widgets"]);
        var widgetEmailNode = Assert.IsType<JsonObject>(widgets[0]);
        var widgetEmailPart = Assert.IsType<JsonObject>(widgetEmailNode["EmailInfoPart"]);

        Assert.Null(widgetEmailPart["Source"]);
        Assert.Equal("widget@example.com", widgetEmailPart["Address"]?.GetValue<string>());
    }

    [Fact]
    public async Task PrepareAsync_WhenANestedItemIsAlreadyInsideTheParent_ShouldKeepItsIdentityOnce()
    {
        // Arrange
        var (service, _, page) = CreateBagService();
        var parent = new ContentItem { ContentItemId = "page-1", ContentType = "Page", Owner = "editor-1" };
        parent.Content["ContactMethods"] = JsonNode.Parse("""{ "ContentItems": [{ "ContentItemId": "email-1", "ContentType": "EmailAddress", "Owner": "owner-1", "Author": "author-1" }] }""");

        // Act
        var prepared = await service.PrepareAsync(
            page,
            Payload("""{ "ContentItemId": "email-1", "ContentType": "EmailAddress", "Owner": "someone-else", "Author": "someone" }, { "ContentItemId": "email-1", "ContentType": "EmailAddress" }"""),
            parent,
            TestContext.Current.CancellationToken);

        // Assert
        var nested = GetNestedItems(prepared);
        Assert.Equal(["email-1", "new-item"], nested.Select(item => item["ContentItemId"].GetValue<string>()));
        Assert.Equal("owner-1", nested[0]["Owner"].GetValue<string>());
        Assert.Equal("author-1", nested[0]["Author"].GetValue<string>());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PrepareAsync_ShouldNeverTakeTheOwnerOrTheAuthorFromThePayload(bool isUpdate)
    {
        // Arrange
        var (service, _, page) = CreateBagService();
        ContentItem Existing() => isUpdate ? new ContentItem { ContentItemId = "page-1", ContentType = "Page", Owner = "caller-1", Author = "caller" } : null;

        // Act
        var named = await service.PrepareAsync(page, JsonNode.Parse("""{ "ContentType": "Page", "DisplayText": "Hi", "Owner": "admin-1", "Author": "admin" }""").AsObject(), Existing(), TestContext.Current.CancellationToken);
        var cleared = await service.PrepareAsync(page, JsonNode.Parse("""{ "ContentType": "Page", "Owner": null, "Author": null }""").AsObject(), Existing(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Hi", named.DisplayText);
        Assert.All([named, cleared], item =>
        {
            Assert.Equal("caller-1", item.Owner);
            Assert.Equal("caller", item.Author);
        });
    }

    [Fact]
    public async Task PrepareAsync_WhenTheWidgetsAreInZones_ShouldPrepareEachZone()
    {
        // Arrange
        var page = CreateContentTypeDefinition("Page", ("WidgetsListPart", "WidgetsListPart"));
        var contentManager = CreateContentManager(NewItems());
        var service = new ContentItemPreparationService(
            contentManager.Object,
            CreateContentDefinitionManager(page, CreateContentTypeDefinition("EmailAddress")).Object,
            [],
            Options.Create(new DocumentJsonSerializerOptions()));

        // Act
        var prepared = await service.PrepareAsync(
            page,
            JsonNode.Parse("""{ "ContentType": "Page", "WidgetsListPart": { "Widgets": { "Header": [{ "ContentItemId": "secret-item", "ContentType": "EmailAddress", "Owner": "admin-1" }] } } }""").AsObject(),
            cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var node = JsonSerializer.SerializeToNode(prepared, new DocumentJsonSerializerOptions().SerializerOptions);
        var widget = node["WidgetsListPart"]["Widgets"]["Header"][0];
        Assert.Equal("new-item", widget["ContentItemId"].GetValue<string>());
        Assert.Equal("caller-1", widget["Owner"].GetValue<string>());
    }

    private static Dictionary<string, ContentItem> NewItems()
        => new(StringComparer.OrdinalIgnoreCase)
        {
            ["Page"] = new() { ContentItemId = "new-page", ContentType = "Page", Owner = "caller-1", Author = "caller" },
            ["EmailAddress"] = new() { ContentItemId = "new-item", ContentType = "EmailAddress", Owner = "caller-1", Author = "caller" },
        };

    private static (ContentItemPreparationService Service, Mock<IContentManager> ContentManager, ContentTypeDefinition Page) CreateBagService()
    {
        var page = CreateContentTypeDefinition("Page", ("ContactMethods", "BagPart"));
        var contentManager = CreateContentManager(NewItems());

        return (
            new ContentItemPreparationService(
                contentManager.Object,
                CreateContentDefinitionManager(page, CreateContentTypeDefinition("EmailAddress")).Object,
                [new BagPartSchema()],
                Options.Create(new DocumentJsonSerializerOptions())),
            contentManager,
            page);
    }

    private static JsonObject Payload(string nestedItems)
        => JsonNode.Parse($$"""{ "ContentType": "Page", "ContactMethods": { "ContentItems": [{{nestedItems}}] } }""").AsObject();

    private static JsonObject[] GetNestedItems(ContentItem contentItem)
        => [.. JsonSerializer.SerializeToNode(contentItem, new DocumentJsonSerializerOptions().SerializerOptions)["ContactMethods"]["ContentItems"].AsArray().Select(item => item.AsObject())];

    [Fact]
    public async Task PrepareAsync_WhenAStoredItemIsSavedAgain_ShouldKeepTheIdsAndOwnersOfTheItemAndItsNestedItems()
    {
        // Arrange
        var page = CreateContentTypeDefinition("Page", ("FlowPart", "FlowPart"));
        var section = CreateContentTypeDefinition("Section", ("Columns", "BagPart"));
        var quote = CreateContentTypeDefinition("Quote");
        var contentManager = CreateContentManager(new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase)
        {
            ["Section"] = new() { ContentItemId = "new-section", ContentType = "Section", Owner = "caller" },
            ["Quote"] = new() { ContentItemId = "new-quote", ContentType = "Quote", Owner = "caller" },
        });
        var service = CreateService(contentManager, page, section, quote);
        var stored = Deserialize(
            """
            {
              "ContentItemId": "page-1",
              "ContentType": "Page",
              "Owner": "page-owner",
              "Author": "page-author",
              "DisplayText": "About",
              "FlowPart": {
                "Widgets": [
                  { "ContentItemId": "quote-1", "ContentType": "Quote", "Owner": "quote-owner", "Author": "quote-author", "DisplayText": "Old title", "CreatedUtc": "2026-01-02T03:04:05Z" },
                  {
                    "ContentItemId": "section-1",
                    "ContentType": "Section",
                    "Owner": "section-owner",
                    "Columns": {
                      "ContentItems": [{ "ContentItemId": "deep-1", "ContentType": "Quote", "Owner": "deep-owner" }]
                    }
                  }
                ]
              }
            }
            """);

        // Act: the first quote changes, the deep one moves out of its section, and two are new, one with a used ID.
        var prepared = await service.PrepareAsync(
            page,
            JsonNode.Parse(
                """
                {
                  "ContentType": "Page",
                  "Owner": "caller",
                  "FlowPart": {
                    "Widgets": [
                      { "ContentItemId": "quote-1", "ContentType": "Quote", "Owner": "caller", "TitlePart": { "Title": "New title" }, "QuotePart": { "Text": "Changed" } },
                      { "ContentItemId": "quote-1", "ContentType": "Quote" },
                      { "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "deep-1", "ContentType": "Quote" }] } },
                      { "ContentItemId": "made-up", "ContentType": "Quote" }
                    ]
                  }
                }
                """).AsObject(),
            stored,
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("page-1", prepared.ContentItemId);
        Assert.Equal("page-owner", prepared.Owner);
        Assert.Equal("page-author", prepared.Author);
        Assert.Equal("About", prepared.DisplayText);

        var widgets = ((JsonObject)prepared.Content)["FlowPart"]["Widgets"].Deserialize<ContentItem[]>(new DocumentJsonSerializerOptions().SerializerOptions);

        Assert.Equal(["quote-1", "new-quote", "new-section", "new-quote"], widgets.Select(widget => widget.ContentItemId));
        Assert.Equal(["quote-owner", "caller", "caller", "caller"], widgets.Select(widget => widget.Owner));
        Assert.Equal("quote-author", widgets[0].Author);
        Assert.Equal("New title", widgets[0].DisplayText);
        Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), widgets[0].CreatedUtc);
        Assert.Equal("Changed", ((JsonObject)widgets[0].Content)["QuotePart"]["Text"].GetValue<string>());

        var deep = Assert.Single(((JsonObject)widgets[2].Content)["Columns"]["ContentItems"].Deserialize<ContentItem[]>(new DocumentJsonSerializerOptions().SerializerOptions));

        Assert.Equal("deep-1", deep.ContentItemId);
        Assert.Equal("deep-owner", deep.Owner);
    }

    [Fact]
    public async Task PrepareAsync_WhenAWidgetZoneIsSavedAgain_ShouldPrepareItsWidgetsAndKeepTheirOwners()
    {
        // Arrange
        var page = CreateContentTypeDefinition("Page", ("WidgetsListPart", "WidgetsListPart"));
        var quote = CreateContentTypeDefinition("Quote");
        var contentManager = CreateContentManager(new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase)
        {
            ["Quote"] = new() { ContentItemId = "new-quote", ContentType = "Quote", Owner = "caller" },
        });
        var stored = Deserialize(
            """
            {
              "ContentItemId": "page-1",
              "ContentType": "Page",
              "WidgetsListPart": {
                "Widgets": {
                  "Header": [{ "ContentItemId": "quote-1", "ContentType": "Quote", "Owner": "owner-1" }],
                  "Footer": [{ "ContentItemId": "quote-2", "ContentType": "Quote", "Owner": "owner-2" }]
                }
              }
            }
            """);

        // Act: the footer gets a new quote, and the header is left out.
        var prepared = await CreateService(contentManager, page, quote).PrepareAsync(
            page,
            JsonNode.Parse("""{ "ContentType": "Page", "WidgetsListPart": { "Widgets": { "Footer": [{ "ContentItemId": "quote-2", "ContentType": "Quote", "Owner": "caller", "TitlePart": { "Title": "Changed" } }, { "ContentType": "Quote" }] } } }""").AsObject(),
            stored,
            TestContext.Current.CancellationToken);

        // Assert
        var zones = ((JsonObject)prepared.Content)["WidgetsListPart"]["Widgets"].Deserialize<Dictionary<string, ContentItem[]>>(new DocumentJsonSerializerOptions().SerializerOptions);

        Assert.Equal("owner-1", Assert.Single(zones["Header"]).Owner);
        Assert.Equal(["quote-2", "new-quote"], zones["Footer"].Select(widget => widget.ContentItemId));
        Assert.Equal(["owner-2", "caller"], zones["Footer"].Select(widget => widget.Owner));
        Assert.Equal("Changed", zones["Footer"][0].DisplayText);
    }

    [Fact]
    public async Task PrepareAsync_WhenThePayloadPullsInAnItemOfItsOwn_ShouldKeepTheOwnerOfThatItem()
    {
        // Arrange
        var page = CreateContentTypeDefinition("Page", ("FlowPart", "FlowPart"));
        var article = CreateContentTypeDefinition("Article");
        var contentManager = CreateContentManager(new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase)
        {
            ["Page"] = new() { ContentItemId = "new-page", ContentType = "Page", Owner = "caller" },
        });
        var stored = new ContentItem { ContentItemId = "article-1", ContentType = "Article", Owner = "article-owner", Author = "article-author" };
        contentManager
            .Setup(x => x.GetAsync("article-1", VersionOptions.DraftRequired))
            .ReturnsAsync(stored);

        // Act
        var prepared = await CreateService(contentManager, page, article).PrepareAsync(
            page,
            JsonNode.Parse("""{ "ContentType": "Page", "FlowPart": { "Widgets": [{ "ContentItemId": "article-1", "ContentType": "Article", "Owner": "caller" }] } }""").AsObject(),
            cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("caller", prepared.Owner);
        Assert.Equal("article-owner", stored.Owner);
        Assert.Equal("article-author", stored.Author);
    }

    [Fact]
    public async Task PrepareAsync_WhenAnItemOfItsOwnClaimsAnotherType_ShouldKeepTheOwnersOfItsNestedItems()
    {
        // Arrange
        var page = CreateContentTypeDefinition("Page", ("FlowPart", "FlowPart"));
        var section = CreateContentTypeDefinition("Section", ("Columns", "BagPart"));
        var contentManager = CreateContentManager(new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase)
        {
            ["Page"] = new() { ContentItemId = "new-page", ContentType = "Page" },
            ["Quote"] = new() { ContentItemId = "new-quote", ContentType = "Quote", Owner = "caller" },
        });
        var stored = Deserialize("""{ "ContentItemId": "section-1", "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "quote-1", "ContentType": "Quote", "Owner": "quote-owner" }] } }""");
        contentManager
            .Setup(x => x.GetAsync("section-1", VersionOptions.DraftRequired))
            .ReturnsAsync(stored);

        // Act
        await CreateService(contentManager, page, section, CreateContentTypeDefinition("Quote"), CreateContentTypeDefinition("Paragraph")).PrepareAsync(
            page,
            JsonNode.Parse("""{ "ContentType": "Page", "FlowPart": { "Widgets": [{ "ContentItemId": "section-1", "ContentType": "Paragraph", "Columns": { "ContentItems": [{ "ContentItemId": "quote-1", "ContentType": "Quote", "Owner": "caller" }] } }] } }""").AsObject(),
            cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var quote = Assert.Single(((JsonObject)stored.Content)["Columns"]["ContentItems"].Deserialize<ContentItem[]>(new DocumentJsonSerializerOptions().SerializerOptions));

        Assert.Equal("Section", stored.ContentType);
        Assert.Equal("quote-1", quote.ContentItemId);
        Assert.Equal("quote-owner", quote.Owner);
    }

    [Theory]
    [InlineData("""{ }""", "Old")]
    [InlineData("""{ "DisplayText": "New" }""", "New")]
    [InlineData("""{ "TitlePart": { "Title": "New" } }""", "New")]
    [InlineData("""{ "DisplayText": "New", "TitlePart": { "Title": "Old" } }""", "New")]
    [InlineData("""{ "DisplayText": "Old", "TitlePart": { "Title": "New" } }""", "New")]
    [InlineData("""{ "DisplayText": "Other", "TitlePart": { "Title": "New" } }""", "New")]
    [InlineData("""{ "DisplayText": "" }""", "Old")]
    public async Task PrepareAsync_ShouldKeepTheTitleAndTheDisplayTextTheSame(string payload, string expected)
    {
        // Arrange
        var page = CreateContentTypeDefinition("Page", ("TitlePart", "TitlePart"));
        var stored = Deserialize("""{ "ContentItemId": "page-1", "ContentType": "Page", "DisplayText": "Old", "TitlePart": { "Title": "Old" } }""");

        // Act
        var prepared = await CreateService(CreateContentManager([]), page).PrepareAsync(page, JsonNode.Parse(payload).AsObject(), stored, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, prepared.DisplayText);
        Assert.Equal(expected, ((JsonObject)prepared.Content)["TitlePart"]["Title"].GetValue<string>());
    }

    [Theory]
    [InlineData("""{ }""", "Old text", "Title")]
    [InlineData("""{ "DisplayText": "Old text", "TitlePart": { "Title": "Title" } }""", "Title", "Title")]
    [InlineData("""{ "DisplayText": "New", "TitlePart": { "Title": "Title" } }""", "New", "New")]
    [InlineData("""{ "DisplayText": "Old text", "TitlePart": { "Title": "New" } }""", "New", "New")]
    [InlineData("""{ "DisplayText": "Old text" }""", "Old text", "Old text")]
    public async Task PrepareAsync_WhenTheStoredTitleAndDisplayTextDiffer_ShouldKeepTheTitleOfAnUnchangedCopy(string payload, string expectedDisplayText, string expectedTitle)
    {
        // Arrange
        var page = CreateContentTypeDefinition("Page", ("TitlePart", "TitlePart"));
        var stored = Deserialize("""{ "ContentItemId": "page-1", "ContentType": "Page", "DisplayText": "Old text", "TitlePart": { "Title": "Title" } }""");

        // Act
        var prepared = await CreateService(CreateContentManager([]), page).PrepareAsync(page, JsonNode.Parse(payload).AsObject(), stored, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expectedDisplayText, prepared.DisplayText);
        Assert.Equal(expectedTitle, ((JsonObject)prepared.Content)["TitlePart"]["Title"].GetValue<string>());
    }

    [Fact]
    public async Task PrepareAsync_WhenTheTypeHasNoTitlePart_ShouldSaveTheDisplayTextOnly()
    {
        // Arrange
        var quote = CreateContentTypeDefinition("Quote");
        var stored = new ContentItem { ContentItemId = "quote-1", ContentType = "Quote", DisplayText = "Old" };

        // Act
        var prepared = await CreateService(CreateContentManager([]), quote).PrepareAsync(quote, JsonNode.Parse("""{ "DisplayText": "New" }""").AsObject(), stored, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("New", prepared.DisplayText);
        Assert.Null(((JsonObject)prepared.Content)["TitlePart"]);
    }

    [Theory]
    [InlineData("""{ "ContentType": "Quote" }""", null)]
    [InlineData("""{ "ContentItemId": "quote-own" }""", null)]
    [InlineData("""{ "TitlePart": { "Title": "No type" } }""", "must include its ContentType")]
    [InlineData("""{ "ContentItemId": "made-up" }""", "must include its ContentType")]
    [InlineData("""{ "ContentType": "Missing" }""", "no content type named 'Missing'")]
    [InlineData("""{ "ContentItemId": "quote-own", "Columns": { "Title": "Not on a quote" } }""", "'Quote' has no part named 'Columns'")]
    [InlineData("""{ "ContentItemId": "quote-own", "ContentType": "Section", "Columns": { "ContentItems": [] } }""", "'Quote' has no part named 'Columns'")]
    [InlineData("""{ "ContentType": 5 }""", "wrong type")]
    [InlineData("""{ "ContentItemId": 5, "ContentType": "Quote" }""", "wrong type")]
    [InlineData("""{ "ContentType": "Quote", "CreatedUtc": 5 }""", "wrong type")]
    [InlineData("""{ "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentType": "Missing" }] } }""", "no content type named 'Missing'")]
    public async Task GetErrorAsync_ShouldSayWhatIsWrongWithANestedItem_AndAskForNoDraft(string nestedItem, string expected)
    {
        // Arrange
        var page = CreateContentTypeDefinition("Page", ("FlowPart", "FlowPart"));
        var section = CreateContentTypeDefinition("Section", ("Columns", "BagPart"));
        var contentManager = CreateContentManager([]);
        contentManager
            .Setup(x => x.GetAsync(It.IsAny<IEnumerable<string>>(), VersionOptions.Latest))
            .ReturnsAsync((IEnumerable<string> contentItemIds, VersionOptions _) => contentItemIds.Contains("quote-own") ? [new ContentItem { ContentItemId = "quote-own", ContentType = "Quote" }] : []);
        var definitions = CreateContentDefinitionManager(page, section, CreateContentTypeDefinition("Quote"));
        definitions
            .Setup(x => x.GetPartDefinitionAsync("Columns"))
            .ReturnsAsync(new ContentPartDefinition("Columns", [], new JsonObject { ["ContentPartSettings"] = new JsonObject { ["Attachable"] = true } }));

        // Act
        var error = await new ContentItemPreparationService(contentManager.Object, definitions.Object, [new FlowPartSchema(), new BagPartSchema()], Options.Create(new DocumentJsonSerializerOptions())).GetErrorAsync(
            page,
            JsonNode.Parse($$"""{ "ContentType": "Page", "FlowPart": { "Widgets": [{{nestedItem}}] } }""").AsObject(),
            TestContext.Current.CancellationToken);

        // Assert
        if (expected is null)
        {
            Assert.Null(error);
        }
        else
        {
            Assert.Contains(expected, error, StringComparison.Ordinal);
        }

        contentManager.Verify(x => x.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()), Times.Never);
    }

    [Fact]
    public async Task PrepareAsync_WhenANewItemNamesItsOwner_ShouldBelongToTheCaller()
    {
        // Arrange
        var article = CreateContentTypeDefinition("Article");
        var contentManager = CreateContentManager(new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase)
        {
            ["Article"] = new() { ContentItemId = "new-article", ContentType = "Article", Owner = "caller", Author = "caller-name" },
        });

        // Act
        var prepared = await CreateService(contentManager, article).PrepareAsync(
            article,
            JsonNode.Parse("""{ "ContentType": "Article", "Owner": "someone", "Author": "someone" }""").AsObject(),
            cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("caller", prepared.Owner);
        Assert.Equal("caller-name", prepared.Author);
    }

    [Fact]
    public async Task PrepareAsync_WhenAFlowWidgetSaysNoSize_ShouldKeepTheStoredOne_OrTakeTheWholeWidth()
    {
        // Arrange: a theme lays a widget out by its size, so one without any is squeezed next to the others.
        var page = CreateContentTypeDefinition("Page", ("FlowPart", "FlowPart"), ("BagPart", "BagPart"));
        var form = CreateContentTypeDefinition("Form", ("FlowPart", "FlowPart"));
        var quote = CreateContentTypeDefinition("Quote");
        var stored = Deserialize("""{ "ContentItemId": "page-1", "ContentType": "Page", "FlowPart": { "Widgets": [{ "ContentItemId": "quote-1", "ContentType": "Quote", "FlowMetadata": { "Alignment": 1, "Size": 50 } }] } }""");
        var contentManager = CreateContentManager(new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase)
        {
            ["Page"] = new() { ContentType = "Page" },
            ["Form"] = new() { ContentType = "Form" },
            ["Quote"] = new() { ContentType = "Quote" },
        });
        var payload = JsonNode.Parse(
            """
            {
              "FlowPart": { "Widgets": [
                { "ContentItemId": "quote-1", "ContentType": "Quote" },
                { "ContentType": "Quote", "FlowMetadata": { "Size": 33 } },
                { "ContentType": "Quote", "FlowMetadata": { "size": 25, "alignment": "right" } },
                { "ContentType": "Form", "FlowPart": { "Widgets": [{ "ContentType": "Quote" }] } }
              ] },
              "BagPart": { "ContentItems": [{ "ContentType": "Quote" }] }
            }
            """).AsObject();

        // Act
        var prepared = await CreateService(contentManager, page, form, quote).PrepareAsync(page, payload, stored, TestContext.Current.CancellationToken);

        // Assert
        var content = (JsonObject)prepared.Content;
        var widgets = content["FlowPart"]["Widgets"].AsArray();

        Assert.Equal([50, 33, 25, 100], widgets.Select(widget => widget["FlowMetadata"].ToObject<FlowMetadata>().Size));
        Assert.Equal(100, widgets[3]["FlowPart"]["Widgets"][0]["FlowMetadata"]["Size"].GetValue<int>());
        Assert.Null(content["BagPart"]["ContentItems"][0]["FlowMetadata"]);

        // Orchard Core's own default is justified text, which tears the words of a heading apart.
        Assert.Equal([FlowAlignment.Center, FlowAlignment.Inherit, FlowAlignment.Right, FlowAlignment.Inherit], widgets.Select(GetAlignment));
        Assert.Equal(FlowAlignment.Inherit, GetAlignment(widgets[3]["FlowPart"]["Widgets"][0]));

        static FlowAlignment GetAlignment(JsonNode widget)
            => widget["FlowMetadata"].ToObject<FlowMetadata>().Alignment;
    }

    private static ContentItemPreparationService CreateService(Mock<IContentManager> contentManager, params ContentTypeDefinition[] definitions)
        => new(
            contentManager.Object,
            CreateContentDefinitionManager(definitions).Object,
            [new FlowPartSchema(), new BagPartSchema()],
            Options.Create(new DocumentJsonSerializerOptions()));

    private static ContentItem Deserialize(string json)
        => JsonSerializer.Deserialize<ContentItem>(json, new DocumentJsonSerializerOptions().SerializerOptions);

    private static Mock<IContentManager> CreateContentManager(Dictionary<string, ContentItem> contentItemsByType)
    {
        var contentManager = new Mock<IContentManager>();

        contentManager
            .Setup(x => x.NewAsync(It.IsAny<string>()))
            .ReturnsAsync((string contentType) => Clone(contentItemsByType[contentType]));

        contentManager
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
            .ReturnsAsync((ContentItem)null);

        return contentManager;
    }

    private static Mock<IContentDefinitionManager> CreateContentDefinitionManager(params ContentTypeDefinition[] contentTypeDefinitions)
    {
        var contentDefinitionManager = new Mock<IContentDefinitionManager>();

        contentDefinitionManager
            .Setup(x => x.GetTypeDefinitionAsync(It.IsAny<string>()))
            .ReturnsAsync((string contentType) => contentTypeDefinitions.FirstOrDefault(definition =>
                string.Equals(definition.Name, contentType, StringComparison.OrdinalIgnoreCase)));

        return contentDefinitionManager;
    }

    private static ContentTypeDefinition CreateContentTypeDefinition(string name, params (string Name, string PartDefinitionName)[] parts)
    {
        var contentTypeDefinition = new ContentTypeDefinition(
            name,
            name,
            parts.Select(static part =>
                new ContentTypePartDefinition(
                    part.Name,
                    new ContentPartDefinition(part.PartDefinitionName, [], []),
                    []))
                .ToArray(),
            []);

        foreach (var part in contentTypeDefinition.Parts)
        {
            part.ContentTypeDefinition = contentTypeDefinition;
        }

        return contentTypeDefinition;
    }

    private static ContentItem Clone(ContentItem contentItem)
        => JsonSerializer.Deserialize<ContentItem>(
            JsonSerializer.Serialize(contentItem, new DocumentJsonSerializerOptions().SerializerOptions),
            new DocumentJsonSerializerOptions().SerializerOptions)!;

    private sealed class TestContainedContentPartSchemaDefinition(string name, string nestedItemsPropertyName)
        : IContentSchemaDefinition, IContainedContentPartSchemaDefinition
    {
        public ContentDefinitionSchemaType Type => ContentDefinitionSchemaType.Part;

        public string Name => name;

        public string NestedItemsPropertyName => nestedItemsPropertyName;

        public ValueTask<IReadOnlyList<string>> GetContainedContentTypesAsync(
            ContentPartSchemaContext context,
            IReadOnlyList<ContentTypeDefinition> knownContentTypeDefinitions,
            CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<IReadOnlyList<string>>([]);

        public ValueTask<JsonSchemaBuilder> GetSettingsSchemaAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(new JsonSchemaBuilder());
    }
}
