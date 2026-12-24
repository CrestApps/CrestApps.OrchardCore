using CrestApps.OrchardCore.Seo.AI;
using CrestApps.OrchardCore.Seo.Services;
using CrestApps.OrchardCore.Tests.AI.Access;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.Tests.Seo;

/// <summary>
/// Who may call the SEO Expert's tools added for "do everything from chat": reading needs View SEO reports, audits need
/// Run SEO audits, settings need Manage the advanced SEO settings, and content changes need the right to edit the item.
/// </summary>
public sealed class SeoChatToolAccessTests
{
    [Theory]
    [InlineData(GetPageSeoReportTool.TheName, "ViewSeoReports")]
    [InlineData(QueueSeoAuditsTool.TheName, "RunSeoAudits")]
    [InlineData(ConfigureSeoAuditsTool.TheName, "ManageAdvancedSeoSettings")]
    [InlineData(ConfigureLlmsTxtTool.TheName, "ManageAdvancedSeoSettings")]
    [InlineData(ConfigureAICrawlersTool.TheName, "ManageAdvancedSeoSettings")]
    [InlineData(ConfigureIndexNowTool.TheName, "ManageAdvancedSeoSettings")]
    [InlineData(SubmitToIndexNowTool.TheName, "ManageAdvancedSeoSettings")]
    public void TheTool_NeedsItsPermission(string toolName, string permissionName)
    {
        // Arrange
        var permission = permissionName switch
        {
            "ViewSeoReports" => AdvancedSeoPermissionsProvider.ViewSeoReports,
            "RunSeoAudits" => AdvancedSeoPermissionsProvider.RunSeoAudits,
            _ => AdvancedSeoPermissionsProvider.ManageAdvancedSeoSettings,
        };

        // Act & Assert
        AIToolAccessTestServices.AssertNeeds(permission, toolName);
    }

    [Fact]
    public async Task AuditSeoPage_NeedsToRunAuditsAndToViewTheReport()
    {
        // Act
        var both = await DecideAuditAsync("RunSeoAudits", "ViewSeoReports");
        var runOnly = await DecideAuditAsync("RunSeoAudits");
        var viewOnly = await DecideAuditAsync("ViewSeoReports");

        // Assert
        Assert.True(both.IsAllowed);
        Assert.False(runOnly.IsAllowed);
        Assert.False(viewOnly.IsAllowed);
    }

    [Fact]
    public async Task SetContentItemSchemaOrg_NeedsToEditTheItem()
    {
        // Arrange
        var harness = new SeoToolHarness((permission, resource) => permission == CommonPermissions.EditContent && resource is global::OrchardCore.ContentManagement.ContentItem { ContentItemId: "4spring0sale0contoso" });
        harness.AddPageType("BlogPost");
        harness.AddItem("4spring0sale0contoso", "BlogPost");
        harness.AddItem("4other0page0contoso", "BlogPost");
        await using var services = harness.Build();

        // Act
        var allowed = await AIToolAccessTestServices.DecideAsync(SetContentItemSchemaOrgTool.TheName, services, new() { ["contentItemId"] = "4spring0sale0contoso" });
        var refused = await AIToolAccessTestServices.DecideAsync(SetContentItemSchemaOrgTool.TheName, services, new() { ["contentItemId"] = "4other0page0contoso" });

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.False(refused.IsAllowed);
    }

    private static async Task<global::CrestApps.Core.AI.Tooling.AIToolAccessDecision> DecideAuditAsync(params string[] granted)
    {
        var harness = new SeoToolHarness((permission, _) => granted.Contains(permission.Name));
        await using var services = harness.Build();

        return await AIToolAccessTestServices.DecideAsync(AuditSeoPageTool.TheName, services, new() { ["url"] = "/blog/spring-sale" });
    }
}
