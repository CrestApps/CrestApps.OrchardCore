using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Seo.AI;
using CrestApps.OrchardCore.Seo.Models;
using CrestApps.OrchardCore.Tests.Agent;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Entities;

namespace CrestApps.OrchardCore.Tests.Seo;

/// <summary>
/// The SEO Expert's page tools: auditing a page now, queueing audits, keeping a page out of the audits and setting a
/// page's own schema.org values. Content changes go to drafts.
/// </summary>
public sealed class SeoPageToolsTests
{
    private const string PageId = "4spring0sale0contoso";

    private readonly SeoToolHarness _harness = new();

    [Fact]
    public async Task AuditSeoPage_APageThatIsNotPublished_SaysOnlyPublishedPagesAreAudited()
    {
        // Arrange
        _harness.AddPageType("BlogPost");
        _harness.AddItem(PageId, "BlogPost", published: false);
        await using var services = _harness.Build();

        // Act
        var result = await SeoToolHarness.InvokeAsync(new AuditSeoPageTool(), services, new() { ["url"] = $"/Admin/Contents/ContentItems/{PageId}/Edit" });

        // Assert
        Assert.Contains("is not published", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AuditSeoPage_APageExcludedFromAudits_SaysHowToIncludeIt()
    {
        // Arrange
        _harness.AddPageType("BlogPost", SeoToolHarness.Part(nameof(SearchOptimizationPart)));
        var item = _harness.AddItem(PageId, "BlogPost");
        item.Alter<SearchOptimizationPart>(part => part.ExcludeFromAudits = true);
        await using var services = _harness.Build();

        // Act
        var result = await SeoToolHarness.InvokeAsync(new AuditSeoPageTool(), services, new() { ["contentItemId"] = PageId });

        // Assert
        Assert.Contains("excluded from audits", result, StringComparison.Ordinal);
        Assert.Contains("updateSearchOptimization", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AuditSeoPage_ATypeTheAuditLeavesOut_SaysSo()
    {
        // Arrange
        _harness.AddPageType("BlogPost").AddPageType("Page");
        _harness.Site.Put(new SeoAuditSettings { ContentTypes = ["Page"] });
        _harness.AddItem(PageId, "BlogPost");
        await using var services = _harness.Build();

        // Act
        var result = await SeoToolHarness.InvokeAsync(new AuditSeoPageTool(), services, new() { ["contentItemId"] = PageId });

        // Assert
        Assert.Contains("are not audited", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AuditSeoPage_AnUnknownArgument_IsRefused()
    {
        // Arrange
        await using var services = _harness.Build();

        // Act
        var result = await SeoToolHarness.InvokeAsync(new AuditSeoPageTool(), services, new() { ["refresh"] = true });

        // Assert
        Assert.Contains("'refresh' is not an argument of auditSeoPage", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetPageSeoReport_NoLongerAuditsAgain_AndPointsToAuditSeoPage()
    {
        // Arrange
        await using var services = _harness.Build();

        // Act
        var result = await SeoToolHarness.InvokeAsync(new GetPageSeoReportTool(), services, new() { ["contentItemId"] = PageId, ["refresh"] = true });

        // Assert
        Assert.Contains("'refresh' is not an argument of getPageSeoReport", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task QueueSeoAudits_ATypeThatIsNotAudited_SaysWhichTypesAre()
    {
        // Arrange
        _harness.AddPageType("BlogPost");
        await using var services = _harness.Build();

        // Act
        var result = await SeoToolHarness.InvokeAsync(new QueueSeoAuditsTool(), services, new() { ["contentType"] = "Widget" });

        // Assert
        Assert.Contains("The audited types are: BlogPost", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdateSearchOptimization_ExcludesThePageFromAuditsInADraft()
    {
        // Arrange
        _harness.AddPageType("BlogPost", SeoToolHarness.Part(nameof(SearchOptimizationPart)));
        var item = _harness.AddItem(PageId, "BlogPost");
        await using var services = _harness.Build();

        // Act
        var json = AgentToolTestContext.ReadJson(await SeoToolHarness.InvokeAsync(new UpdateSearchOptimizationTool(), services, new()
        {
            ["contentItemId"] = PageId,
            ["excludeFromAudits"] = true,
            ["relatedKeyphrases"] = new[] { "garden tools", "spring sale" },
        }));

        // Assert
        Assert.Equal("draft", json.GetProperty("saved").GetString());
        Assert.True(item.TryGet<SearchOptimizationPart>(out var part));
        Assert.True(part.ExcludeFromAudits);
        Assert.Equal(["garden tools", "spring sale"], part.RelatedKeyphrases);
        _harness.ContentManager.Verify(manager => manager.SaveDraftAsync(item), Times.Once);
        _harness.ContentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task SetContentItemSchemaOrg_WithOnlyTheId_ReadsTheEditableProperties()
    {
        // Arrange
        AddSchemaOrgType();
        var item = _harness.AddItem(PageId, "BlogPost");
        item.Alter<SchemaOrgPart>(part => part.Values = new(StringComparer.Ordinal) { ["author"] = "Contoso editors" });
        await using var services = _harness.Build();

        // Act
        var json = AgentToolTestContext.ReadJson(await SeoToolHarness.InvokeAsync(new SetContentItemSchemaOrgTool(), services, new() { ["contentItemId"] = PageId }));

        // Assert
        Assert.Equal("BlogPosting", json.GetProperty("schemaType").GetString());
        Assert.Equal("author", Assert.Single(json.GetProperty("editableProperties").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal("Contoso editors", json.GetProperty("values").GetProperty("author").GetString());
        _harness.ContentManager.Verify(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task SetContentItemSchemaOrg_SavesAnEditableValueToADraft()
    {
        // Arrange
        AddSchemaOrgType();
        var item = _harness.AddItem(PageId, "BlogPost");
        await using var services = _harness.Build();

        // Act
        var json = AgentToolTestContext.ReadJson(await SeoToolHarness.InvokeAsync(new SetContentItemSchemaOrgTool(), services, new()
        {
            ["contentItemId"] = PageId,
            ["values"] = new Dictionary<string, string> { ["author"] = "  Contoso editors  " },
        }));

        // Assert
        Assert.Equal("draft", json.GetProperty("saved").GetString());
        Assert.True(item.TryGet<SchemaOrgPart>(out var part));
        Assert.Equal("Contoso editors", part.Values["author"]);
        _harness.ContentManager.Verify(manager => manager.SaveDraftAsync(item), Times.Once);
        _harness.ContentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task SetContentItemSchemaOrg_APropertyMappedToAField_IsRefusedAndNothingIsSaved()
    {
        // Arrange
        AddSchemaOrgType();
        _harness.AddItem(PageId, "BlogPost");
        await using var services = _harness.Build();

        // Act
        var result = await SeoToolHarness.InvokeAsync(new SetContentItemSchemaOrgTool(), services, new()
        {
            ["contentItemId"] = PageId,
            ["values"] = new Dictionary<string, string> { ["headline"] = "Spring sale" },
        });

        // Assert
        Assert.Contains("'headline' is not a property this content type leaves to editors", result, StringComparison.Ordinal);
        _harness.ContentManager.Verify(manager => manager.SaveDraftAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task SetContentItemSchemaOrg_ATypeWithoutTheSchemaOrgPart_PointsToTheTypeTool()
    {
        // Arrange
        _harness.AddPageType("BlogPost");
        _harness.AddItem(PageId, "BlogPost");
        await using var services = _harness.Build();

        // Act
        var result = await SeoToolHarness.InvokeAsync(new SetContentItemSchemaOrgTool(), services, new() { ["contentItemId"] = PageId });

        // Assert
        Assert.Contains("configureContentTypeSchemaOrg", result, StringComparison.Ordinal);
    }

    private void AddSchemaOrgType()
    {
        var settings = new JsonObject
        {
            [nameof(SchemaOrgPartSettings)] = new JsonObject
            {
                [nameof(SchemaOrgPartSettings.SchemaType)] = "BlogPosting",
                [nameof(SchemaOrgPartSettings.Properties)] = new JsonArray
                {
                    new JsonObject { ["Name"] = "author", ["Source"] = nameof(SchemaOrgValueSource.Editor) },
                    new JsonObject { ["Name"] = "headline", ["Source"] = nameof(SchemaOrgValueSource.Content), ["Value"] = "DisplayText" },
                },
            },
        };

        _harness.AddPageType("BlogPost", SeoToolHarness.Part(nameof(SchemaOrgPart), settings));
    }
}
