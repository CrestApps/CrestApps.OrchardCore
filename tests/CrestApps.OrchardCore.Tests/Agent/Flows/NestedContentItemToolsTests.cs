using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.Contents;
using CrestApps.OrchardCore.AI.Agent.Flows;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Builders;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Flows.Models;
using OrchardCore.Json;
using OrchardCore.Security.Permissions;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Agent.Flows;

/// <summary>
/// The tools that list (getContentItem with include nested), add, update, move and remove the content items nested in a page's Flow and Bag parts. They
/// change one nested item and leave the rest of the page as it was, for any caller, anonymous or holding no permission.
/// </summary>
public sealed class NestedContentItemToolsTests
{
    [Fact]
    public async Task GetContentItem_WithNested_ReturnsTheOutlineWithChildrenAfterTheirParent()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new GetContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["include"] = new[] { "nested" },
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result).GetProperty("nested");
        var items = json.GetProperty("items").EnumerateArray().ToList();

        Assert.Equal(3, json.GetProperty("total").GetInt32());
        Assert.Equal(new[] { "widget-1", "section-1", "column-1" }, items.Select(item => item.GetProperty("nestedContentItemId").GetString()));

        var column = items[2];

        Assert.Equal("Columns", column.GetProperty("part").GetString());
        Assert.Equal("bag", column.GetProperty("kind").GetString());
        Assert.Equal(2, column.GetProperty("depth").GetInt32());
        Assert.Equal(0, column.GetProperty("position").GetInt32());
        Assert.Equal("section-1", column.GetProperty("parentNestedContentItemId").GetString());
        Assert.Equal(1, items[1].GetProperty("position").GetInt32());
    }

    [Theory]
    [InlineData("""{ "ContentType": "Quote", "LiquidPart": { "Liquid": "{{ 1 }}" } }""", "LiquidPart")]
    [InlineData("""{ "ContentType": "Quote", "QuotePart": { "Text": "a", "text": "b" } }""", "text")]
    public async Task SaveNestedContentItem_WithContentItsTypeHasNoPlaceFor_SavesNothing(string payload, string named)
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["contentItem"] = JsonNode.Parse(payload),
        });

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains($"'{named}'", result, StringComparison.Ordinal);
        Assert.Equal(2, harness.Widgets.Count);
        harness.ContentManager.Verify(manager => manager.UpdateAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task SaveNestedContentItem_ForANewWidget_InsertsItAfterTheGivenSiblingAndLeavesTheRestOfThePage()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["afterId"] = "widget-1",
            ["contentItem"] = new JsonObject
            {
                ["ContentType"] = "Quote",
                ["QuotePart"] = new JsonObject
                {
                    ["Text"] = "Well done.",
                },
            },
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.True(json.GetProperty("saved").GetBoolean());
        Assert.Equal("added", json.GetProperty("action").GetString());
        Assert.Equal("new-1", json.GetProperty("nestedContentItemId").GetString());
        Assert.Equal(1, json.GetProperty("position").GetInt32());

        var widgets = harness.Widgets;

        Assert.Equal(new[] { "widget-1", "new-1", "section-1" }, widgets.Select(widget => widget["ContentItemId"].GetValue<string>()));
        Assert.Equal("Well done.", widgets[1]["QuotePart"]["Text"].GetValue<string>());
        Assert.Equal(FlowAlignment.Inherit, widgets[1][nameof(FlowMetadata)].ToObject<FlowMetadata>().Alignment);
        Assert.Equal("First paragraph", widgets[0]["ParagraphPart"]["Text"].GetValue<string>());
        Assert.Equal("column-1", widgets[2]["Columns"]["ContentItems"][0]["ContentItemId"].GetValue<string>());

        // The parent keeps what the tool did not touch.
        Assert.Equal("owner-1", harness.Page.Owner);
        Assert.Equal("About", harness.Page.DisplayText);
        Assert.Equal("About us", ((JsonObject)harness.Page.Content)["TitlePart"]["Title"].GetValue<string>());

        harness.ContentManager.Verify(manager => manager.UpdateAsync(harness.Page), Times.Once);
        harness.ContentManager.Verify(manager => manager.SaveDraftAsync(harness.Page), Times.Once);
        harness.ContentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task SaveNestedContentItem_ForAnExistingNestedItem_MergesTheGivenFieldsAndKeepsItsId()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["nestedContentItemId"] = "column-1",
            ["isDraft"] = false,
            ["contentItem"] = new JsonObject
            {
                ["ParagraphPart"] = new JsonObject
                {
                    ["Text"] = "Changed column",
                },
            },
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("updated", json.GetProperty("action").GetString());
        Assert.Equal("Columns", json.GetProperty("part").GetString());

        var column = harness.Widgets[1]["Columns"]["ContentItems"][0];

        Assert.Equal("column-1", column["ContentItemId"].GetValue<string>());
        Assert.Equal("Paragraph", column["ContentType"].GetValue<string>());
        Assert.Equal("Changed column", column["ParagraphPart"]["Text"].GetValue<string>());
        Assert.Equal("First paragraph", harness.Widgets[0]["ParagraphPart"]["Text"].GetValue<string>());
        harness.ContentManager.Verify(manager => manager.PublishAsync(harness.Page), Times.Once);
        harness.ContentManager.Verify(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Theory]
    [InlineData("Size", null, FlowAlignment.Inherit)]
    [InlineData("size", "center", FlowAlignment.Center)]
    public async Task SaveNestedContentItem_WhenAWidgetWithoutALayoutGetsASize_FillsInOnlyWhatTheCallLeavesOut(string sizeName, string alignment, FlowAlignment expected)
    {
        // Arrange: a widget of a recipe has no layout of its own. Orchard Core reads names in any case.
        var harness = new Harness();
        var layout = new JsonObject { [sizeName] = 50 };

        if (alignment is not null)
        {
            layout["alignment"] = alignment;
        }

        // Act
        await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["nestedContentItemId"] = "widget-1",
            ["contentItem"] = new JsonObject { [nameof(FlowMetadata)] = layout },
        });

        // Assert
        var metadata = harness.Widgets[0][nameof(FlowMetadata)].ToObject<FlowMetadata>();

        Assert.Equal(expected, metadata.Alignment);
        Assert.Equal(50, metadata.Size);
    }

    [Fact]
    public async Task SaveNestedContentItem_WithAnEmptyAfterId_MovesTheNestedItemFirstInItsList()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["nestedContentItemId"] = "section-1",
            ["afterId"] = string.Empty,
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("moved", json.GetProperty("action").GetString());
        Assert.Equal(0, json.GetProperty("position").GetInt32());
        Assert.Equal(new[] { "section-1", "widget-1" }, harness.Widgets.Select(widget => widget["ContentItemId"].GetValue<string>()));
        Assert.Equal("column-1", harness.Widgets[0]["Columns"]["ContentItems"][0]["ContentItemId"].GetValue<string>());
    }

    [Fact]
    public async Task SaveNestedContentItem_WithAnAfterId_MovesTheNestedItemRightAfterThatSibling()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["nestedContentItemId"] = "widget-1",
            ["afterId"] = "section-1",
        });

        // Assert
        Assert.Equal(1, AgentToolTestContext.ReadJson(result).GetProperty("position").GetInt32());
        Assert.Equal(new[] { "section-1", "widget-1" }, harness.Widgets.Select(widget => widget["ContentItemId"].GetValue<string>()));
    }

    [Theory]
    [InlineData("column-1", "is not a nested item of the target list")]
    [InlineData("nope", "is not a nested item of the target list")]
    [InlineData("section-1", "cannot be placed after itself")]
    public async Task SaveNestedContentItem_WhenTheAfterIdIsNotASiblingInTheList_SavesNothing(string afterId, string expected)
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["nestedContentItemId"] = "section-1",
            ["afterId"] = afterId,
        });

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Equal(new[] { "widget-1", "section-1" }, harness.Widgets.Select(widget => widget["ContentItemId"].GetValue<string>()));
        harness.VerifyNothingSaved();
    }

    [Theory]
    [InlineData("Article", null, "takes widgets only")]
    [InlineData("Quote", "section-1", "takes these content types only: Paragraph")]
    [InlineData("Nope", null, "no content type named 'Nope'")]
    public async Task SaveNestedContentItem_WhenTheContentTypeIsNotAllowedInTheList_SavesNothing(string contentType, string parentNestedContentItemId, string expected)
    {
        // Arrange
        var harness = new Harness();
        var arguments = new Dictionary<string, object>
        {
            ["contentItemId"] = "page-1",
            ["contentItem"] = new JsonObject
            {
                ["ContentType"] = contentType,
            },
        };

        if (parentNestedContentItemId is not null)
        {
            arguments["parentNestedContentItemId"] = parentNestedContentItemId;
        }

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, arguments);

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        harness.VerifyNothingSaved();
    }

    [Fact]
    public async Task SaveNestedContentItem_WhenTheParentIsNotValid_CancelsTheChange()
    {
        // Arrange
        var harness = new Harness();
        var failure = new ContentValidateResult();
        failure.Fail(new ValidationResult("The quote is too long."));
        harness.ContentManager.Setup(manager => manager.ValidateAsync(harness.Page)).ReturnsAsync(failure);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["contentItem"] = new JsonObject
            {
                ["ContentType"] = "Quote",
            },
        });

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains("The quote is too long.", result, StringComparison.Ordinal);
        harness.Session.Verify(session => session.ResetAsync(), Times.Once);

        // A canceled session would save nothing of the rest of the chat message.
        harness.Session.Verify(session => session.CancelAsync(), Times.Never);
        harness.ContentManager.Verify(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task RemoveNestedContentItem_RemovesTheItemAndWhatIsNestedInIt()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new RemoveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["nestedContentItemId"] = "section-1",
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.True(json.GetProperty("removed").GetBoolean());
        Assert.Equal(1, json.GetProperty("removedNestedItems").GetInt32());
        Assert.Equal("widget-1", Assert.Single(harness.Widgets)["ContentItemId"].GetValue<string>());
        harness.ContentManager.Verify(manager => manager.SaveDraftAsync(harness.Page), Times.Once);
    }

    [Fact]
    public async Task RemoveNestedContentItem_WhenNobodyIsSignedIn_RemovesTheItemAndPublishesThePage()
    {
        // Arrange
        var harness = new Harness(signedIn: false);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new RemoveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["nestedContentItemId"] = "widget-1",
            ["isDraft"] = false,
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.True(json.GetProperty("removed").GetBoolean());
        Assert.Equal("section-1", Assert.Single(harness.Widgets)["ContentItemId"].GetValue<string>());
        harness.ContentManager.Verify(manager => manager.PublishAsync(harness.Page), Times.Once);
    }

    [Fact]
    public async Task SaveNestedContentItem_WhenTheCallerHoldsNoPermission_UpdatesTheNestedItem()
    {
        // Arrange
        var harness = new Harness(authorize: (_, _) => false);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["nestedContentItemId"] = "widget-1",
            ["contentItem"] = new JsonObject
            {
                ["ParagraphPart"] = new JsonObject
                {
                    ["Text"] = "Changed paragraph",
                },
            },
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.Equal("updated", json.GetProperty("action").GetString());
        Assert.Equal("Changed paragraph", harness.Widgets[0]["ParagraphPart"]["Text"].GetValue<string>());
        harness.ContentManager.Verify(manager => manager.SaveDraftAsync(harness.Page), Times.Once);
    }

    [Fact]
    public async Task RemoveNestedContentItem_WhenTheNestedItemIsNotOnThePage_RemovesNothing()
    {
        // Arrange
        var harness = new Harness();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new RemoveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["nestedContentItemId"] = "nope",
        });

        // Assert
        Assert.StartsWith("Nothing was removed", result, StringComparison.Ordinal);
        Assert.Equal(2, harness.Widgets.Count);
        harness.VerifyNothingSaved();
    }

    [Fact]
    public async Task TheContentOfTheCall_CountsForThePermissionOnThePage()
    {
        // Arrange: as Orchard Core's rule for Liquid, which refuses the page by the types of the items nested in it.
        var harness = new Harness(authorize: (_, resource) =>
            resource is not ContentItem { ContentType: "Page" } page ||
            !((JsonObject)page.Content).ToJsonString().Contains("\"ContentType\":\"Article\"", StringComparison.Ordinal));

        // Act
        var paragraph = await AIToolAccessTestServices.DecideAsync(SaveNestedContentItemTool.TheName, harness.Services, new() { ["contentItemId"] = "page-1", ["contentItem"] = """{ "ContentType": "Paragraph" }""" });
        var article = await AIToolAccessTestServices.DecideAsync(SaveNestedContentItemTool.TheName, harness.Services, new() { ["contentItemId"] = "page-1", ["contentItem"] = """{ "contentType": "Article" }""" });

        // Assert
        Assert.True(paragraph.IsAllowed);
        Assert.False(article.IsAllowed);
    }

    [Fact]
    public async Task SaveNestedContentItem_ForAnExistingNestedItem_KeepsItsOwnerAndTheItemsNestedInIt()
    {
        // Arrange
        var harness = new Harness();
        harness.Widgets[1]["Owner"] = "owner-1";
        harness.Widgets[1]["Columns"]["ContentItems"][0]["Owner"] = "owner-2";

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["nestedContentItemId"] = "section-1",
            ["contentItem"] = JsonNode.Parse(
                """
                {
                  "owner": "user-1",
                  "Owner": "user-1",
                  "TitlePart": { "Title": "Three columns" },
                  "Columns": {
                    "ContentItems": [
                      { "ContentItemId": "column-1", "ContentType": "Paragraph", "Owner": "user-1", "ParagraphPart": { "Text": "Changed column" } },
                      { "ContentItemId": "column-1", "ContentType": "Paragraph", "ParagraphPart": { "Text": "A copy" } }
                    ]
                  }
                }
                """),
        });

        // Assert
        Assert.True(AgentToolTestContext.ReadJson(result).GetProperty("saved").GetBoolean());

        var section = harness.Widgets[1];
        var columns = section["Columns"]["ContentItems"].AsArray();

        Assert.Equal("section-1", section["ContentItemId"].GetValue<string>());
        Assert.Equal("owner-1", section["Owner"].GetValue<string>());
        Assert.Equal("Three columns", section["DisplayText"].GetValue<string>());
        Assert.Single(section.AsObject(), property => string.Equals(property.Key, "Owner", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(new[] { "column-1", "new-2" }, columns.Select(column => column["ContentItemId"].GetValue<string>()));
        Assert.Equal("owner-2", columns[0]["Owner"].GetValue<string>());
        Assert.Equal("Changed column", columns[0]["ParagraphPart"]["Text"].GetValue<string>());
    }

    [Fact]
    public async Task SaveNestedContentItem_ForANewNestedItem_NeverTakesAnIdFromThePayload()
    {
        // Arrange
        var harness = new Harness();

        // Act
        await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["contentItem"] = JsonNode.Parse("""{ "contentItemId": "none", "ContentItemId": "widget-1", "ContentType": "Quote" }"""),
        });

        // Assert
        Assert.Equal(new[] { "widget-1", "section-1", "new-1" }, harness.Widgets.Select(widget => widget["ContentItemId"].GetValue<string>()));
        harness.ContentManager.Verify(manager => manager.GetAsync("widget-1", It.IsAny<VersionOptions>()), Times.Never);
    }

    [Fact]
    public async Task ANestedItemOfASecurableType_NeedsThePermissionOnThatItem()
    {
        // Arrange: the caller may edit the page, but no quote, and delete no section.
        var harness = new Harness(authorize: (permission, resource) => (resource as ContentItem)?.ContentType switch
        {
            "Quote" => false,
            "Section" => permission.Name != "DeleteContent",
            _ => true,
        });

        // Act
        var addQuote = await AIToolAccessTestServices.DecideAsync(SaveNestedContentItemTool.TheName, harness.Services, new() { ["contentItemId"] = "page-1", ["contentItem"] = """{ "ContentType": "Quote" }""" });
        var addParagraph = await AIToolAccessTestServices.DecideAsync(SaveNestedContentItemTool.TheName, harness.Services, new() { ["contentItemId"] = "page-1", ["contentItem"] = """{ "contentType": "Paragraph" }""" });
        var addQuoteInside = await AIToolAccessTestServices.DecideAsync(SaveNestedContentItemTool.TheName, harness.Services, new() { ["contentItemId"] = "page-1", ["contentItem"] = """{ "ContentType": "Section", "Columns": { "ContentItems": [ { "contentType": "Quote" } ] } }""" });
        var removeSection = await AIToolAccessTestServices.DecideAsync(RemoveNestedContentItemTool.TheName, harness.Services, new() { ["contentItemId"] = "page-1", ["nestedContentItemId"] = "section-1" });
        var editSection = await AIToolAccessTestServices.DecideAsync(SaveNestedContentItemTool.TheName, harness.Services, new() { ["contentItemId"] = "page-1", ["nestedContentItemId"] = "section-1" });
        var removeParagraph = await AIToolAccessTestServices.DecideAsync(RemoveNestedContentItemTool.TheName, harness.Services, new() { ["contentItemId"] = "page-1", ["nestedContentItemId"] = "widget-1" });

        // Assert
        Assert.False(addQuote.IsAllowed);
        Assert.True(addParagraph.IsAllowed);
        Assert.False(addQuoteInside.IsAllowed);
        Assert.False(removeSection.IsAllowed);
        Assert.True(editSection.IsAllowed);
        Assert.True(removeParagraph.IsAllowed);
    }

    [Theory]
    [InlineData("section-1", "afterId", "missing", "is not a nested item of the target list")]
    [InlineData("section-1", "part", "Missing", "no list that matches")]
    [InlineData("section-1", "parentNestedContentItemId", "missing", "there is no nested item with the ID")]
    [InlineData("section-1", "parentNestedContentItemId", "section-1", "cannot be moved into itself")]
    [InlineData(null, "afterId", "missing", "is not a nested item of the target list")]
    [InlineData(null, "part", "Missing", "no list that matches")]
    public async Task SaveNestedContentItem_WhenThePlaceIsNotValid_ChangesNoContentItemOfItsOwn(string nestedContentItemId, string argument, string value, string expected)
    {
        // Arrange
        var harness = new Harness();
        var article = harness.AddArticle();
        var arguments = new Dictionary<string, object>
        {
            ["contentItemId"] = "page-1",
            ["contentItem"] = CreateSectionWithTheArticle(),
            [argument] = value,
        };

        if (nestedContentItemId is not null)
        {
            arguments["nestedContentItemId"] = nestedContentItemId;
        }

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, arguments);

        // Assert
        Assert.StartsWith("Nothing was saved", result);
        Assert.Contains(expected, result);
        Assert.Null(((JsonObject)article.Content)["TitlePart"]);
        harness.VerifyNothingSaved();
    }

    [Fact]
    public async Task SaveNestedContentItem_ThatUpdatesAndMovesTheItem_SavesBoth()
    {
        // Arrange
        var harness = new Harness();
        var article = harness.AddArticle();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["nestedContentItemId"] = "section-1",
            ["afterId"] = string.Empty,
            ["contentItem"] = CreateSectionWithTheArticle(),
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);

        Assert.True(json.GetProperty("saved").GetBoolean());
        Assert.Equal("updatedAndMoved", json.GetProperty("action").GetString());
        Assert.Equal(0, json.GetProperty("position").GetInt32());
        Assert.Equal(new[] { "section-1", "widget-1" }, harness.Widgets.Select(widget => widget["ContentItemId"].GetValue<string>()));
        Assert.Equal("article-1", harness.Widgets[0]["Columns"]["ContentItems"][0]["ContentItemId"].GetValue<string>());
        Assert.Equal("Changed", ((JsonObject)article.Content)["TitlePart"]["Title"].GetValue<string>());
    }

    [Theory]
    [InlineData("section-1", """{ "TitlePart": { "Title": "No type" } }""", "must include its ContentType")]
    [InlineData("section-1", """{ "ContentType": "Missing" }""", "no content type named 'Missing'")]
    [InlineData(null, """{ "TitlePart": { "Title": "No type" } }""", "must include its ContentType")]
    [InlineData(null, """{ "ContentType": "Missing" }""", "no content type named 'Missing'")]
    public async Task SaveNestedContentItem_WhenANestedItemHasNoValidType_ChangesNoContentItemOfItsOwn(string nestedContentItemId, string nestedItem, string expected)
    {
        // Arrange
        var harness = new Harness();
        var article = harness.AddArticle();
        var section = CreateSectionWithTheArticle();
        section["Columns"]["ContentItems"].AsArray().Add(JsonNode.Parse(nestedItem));

        var arguments = new Dictionary<string, object>
        {
            ["contentItemId"] = "page-1",
            ["contentItem"] = section,
        };

        if (nestedContentItemId is not null)
        {
            arguments["nestedContentItemId"] = nestedContentItemId;
        }

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, arguments);

        // Assert
        Assert.StartsWith("Nothing was saved", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Null(((JsonObject)article.Content)["TitlePart"]);
        harness.VerifyNothingSaved();
    }

    [Fact]
    public async Task SaveNestedContentItem_WithAnUnchangedCopy_KeepsTheTitleThatDiffersFromTheDisplayText()
    {
        // Arrange
        var harness = new Harness();
        harness.Widgets[1]["TitlePart"] = new JsonObject { ["Title"] = "Three columns" };

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["nestedContentItemId"] = "section-1",
            ["contentItem"] = JsonNode.Parse("""{ "DisplayText": "Two columns", "TitlePart": { "Title": "Three columns" } }"""),
        });

        // Assert
        Assert.Contains("\"saved\":true", result, StringComparison.Ordinal);
        Assert.Equal("Three columns", harness.Widgets[1]["DisplayText"].GetValue<string>());
        Assert.Equal("Three columns", harness.Widgets[1]["TitlePart"]["Title"].GetValue<string>());
    }

    [Fact]
    public async Task SaveNestedContentItem_WithADisplayTextOnly_RenamesTheItemAndItsTitle()
    {
        // Arrange
        var harness = new Harness();

        // Act
        await AgentToolTestContext.InvokeAsync(new SaveNestedContentItemTool(), harness.Services, new()
        {
            ["contentItemId"] = "page-1",
            ["nestedContentItemId"] = "section-1",
            ["contentItem"] = JsonNode.Parse("""{ "DisplayText": "Three columns" }"""),
        });

        // Assert
        Assert.Equal("Three columns", harness.Widgets[1]["DisplayText"].GetValue<string>());
        Assert.Equal("Three columns", harness.Widgets[1]["TitlePart"]["Title"].GetValue<string>());
        Assert.Single(harness.Widgets[1]["Columns"]["ContentItems"].AsArray());
    }

    private static JsonNode CreateSectionWithTheArticle()
        => JsonNode.Parse("""{ "ContentType": "Section", "Columns": { "ContentItems": [{ "ContentItemId": "article-1", "ContentType": "Article", "TitlePart": { "Title": "Changed" } }] } }""");

    /// <summary>
    /// A page with a Flow part that holds a paragraph and a section; the section has a Bag part named Columns that
    /// takes paragraphs only and holds one.
    /// </summary>
    private sealed class Harness
    {
        private static readonly JsonSerializerOptions _serializerOptions = new DocumentJsonSerializerOptions().SerializerOptions;

        public Harness(bool signedIn = true, Func<Permission, object, bool> authorize = null)
        {
            var definitions = new[]
            {
                new ContentTypeDefinitionBuilder().WithName("Page").WithPart("TitlePart").WithPart("FlowPart").Build(),
                new ContentTypeDefinitionBuilder().WithName("Paragraph").Stereotype("Widget").WithPart("ParagraphPart").Build(),
                new ContentTypeDefinitionBuilder().WithName("Quote").Stereotype("Widget").Securable().WithPart("QuotePart").Build(),
                new ContentTypeDefinitionBuilder().WithName("Article").WithPart("TitlePart").Build(),
                new ContentTypeDefinitionBuilder().WithName("Section").Stereotype("Widget").Securable().WithPart("TitlePart")
                    .WithPart("Columns", "BagPart", part => part.WithSettings(new BagPartSettings
                    {
                        ContainedContentTypes = ["Paragraph"],
                    }))
                    .Build(),
            };

            Page = JsonSerializer.Deserialize<ContentItem>(
                """
                {
                  "ContentItemId": "page-1",
                  "ContentItemVersionId": "version-1",
                  "ContentType": "Page",
                  "DisplayText": "About",
                  "Latest": true,
                  "Published": true,
                  "Owner": "owner-1",
                  "Author": "jane",
                  "TitlePart": {
                    "Title": "About us"
                  },
                  "FlowPart": {
                    "Widgets": [
                      {
                        "ContentItemId": "widget-1",
                        "ContentType": "Paragraph",
                        "DisplayText": "Intro",
                        "ParagraphPart": {
                          "Text": "First paragraph"
                        }
                      },
                      {
                        "ContentItemId": "section-1",
                        "ContentType": "Section",
                        "DisplayText": "Two columns",
                        "Columns": {
                          "ContentItems": [
                            {
                              "ContentItemId": "column-1",
                              "ContentType": "Paragraph",
                              "ParagraphPart": {
                                "Text": "Left column"
                              }
                            }
                          ]
                        }
                      }
                    ]
                  }
                }
                """,
                _serializerOptions);

            var newItems = 0;

            ContentManager.Setup(manager => manager.GetAsync("page-1", It.IsAny<VersionOptions>())).ReturnsAsync(Page);
            ContentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(new ContentValidateResult());
            ContentManager.Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>())).ReturnsAsync(true);
            ContentManager
                .Setup(manager => manager.NewAsync(It.IsAny<string>()))
                .ReturnsAsync((string contentType) => new ContentItem
                {
                    ContentItemId = $"new-{++newItems}",
                    ContentType = contentType,
                });

            var contentDefinitionManager = new Mock<IContentDefinitionManager>();
            contentDefinitionManager
                .Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>()))
                .ReturnsAsync((string name) => definitions.FirstOrDefault(definition => string.Equals(definition.Name, name, StringComparison.OrdinalIgnoreCase)));

            var services = AgentToolTestContext.CreateServices(signedIn, authorize);

            services.AddSingleton(ContentManager.Object);
            services.AddSingleton(contentDefinitionManager.Object);
            services.AddSingleton<IContentItemPayloadAssistanceService>(new AcceptingPayloadAssistanceService());
            services.AddSingleton(Session.Object);
            services.AddSingleton(new ContentItemPreparationService(
                ContentManager.Object,
                contentDefinitionManager.Object,
                [],
                Options.Create(new DocumentJsonSerializerOptions())));

            Services = services.BuildServiceProvider();
        }

        public ContentItem Page { get; }

        public Mock<IContentManager> ContentManager { get; } = new();

        public Mock<YSession> Session { get; } = new();

        public ServiceProvider Services { get; }

        public JsonArray Widgets
            => ((JsonObject)Page.Content)[nameof(FlowPart)][nameof(FlowPart.Widgets)].AsArray();

        /// <summary>
        /// Adds a content item of its own, which a payload can name by its ID.
        /// </summary>
        public ContentItem AddArticle()
        {
            var article = new ContentItem
            {
                ContentItemId = "article-1",
                ContentType = "Article",
            };

            ContentManager.Setup(manager => manager.GetAsync("article-1", It.IsAny<VersionOptions>())).ReturnsAsync(article);

            return article;
        }

        public void VerifyNothingSaved()
        {
            ContentManager.Verify(manager => manager.GetAsync(It.IsAny<string>(), VersionOptions.DraftRequired), Times.Never);
            ContentManager.Verify(manager => manager.UpdateAsync(It.IsAny<ContentItem>()), Times.Never);
            ContentManager.Verify(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>()), Times.Never);
            ContentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
        }
    }

    private sealed class AcceptingPayloadAssistanceService : IContentItemPayloadAssistanceService
    {
        public ValueTask<ContentItemPayloadValidationResult> ValidateAsync(
            ContentTypeDefinition contentDefinition,
            JsonNode inputNode,
            CancellationToken cancellationToken = default)
            => ValueTask.FromResult(ContentItemPayloadValidationResult.Success);

        public ValueTask<string> GetGuidanceAsync(ContentTypeDefinition contentDefinition, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(string.Empty);
    }
}
