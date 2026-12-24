using System.Text.Json.Nodes;
using CrestApps.OrchardCore.AI.Agent.BackgroundTasks;
using CrestApps.OrchardCore.AI.Agent.DataLocalization;
using CrestApps.OrchardCore.AI.Agent.UrlRewriting;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Agent.SiteOperations;

/// <summary>
/// The site operations tools check no permission: whoever can chat with the profile may run them, a visitor who is not
/// signed in and a signed-in caller who holds no permission alike.
/// </summary>
public sealed class SiteOperationsToolCallerTests
{
    public static TheoryData<string> Tools => new()
    {
        ListBackgroundTasksTool.TheName,
        RunBackgroundTaskTool.TheName,
        ListUrlRewriteRulesTool.TheName,
        SaveUrlRewriteRuleTool.TheName,
        DeleteUrlRewriteRuleTool.TheName,
        ListDynamicTranslationsTool.TheName,
        SaveDynamicTranslationsTool.TheName,
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenNobodyIsSignedIn_RunsWithoutAnyPermissionCheck(string toolName)
    {
        // Arrange
        var harness = new SiteOperationsToolHarness
        {
            SignedIn = false,
        };

        using var services = harness.Build();
        var (tool, arguments) = Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.False(string.IsNullOrEmpty(result));
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenTheCallerHoldsNoPermission_RunsWithoutAnyPermissionCheck(string toolName)
    {
        // Arrange
        var harness = new SiteOperationsToolHarness
        {
            Authorize = (_, _) => false,
        };

        using var services = harness.Build();
        var (tool, arguments) = Create(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.False(string.IsNullOrEmpty(result));
        Assert.DoesNotContain("not allowed", result, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Fact]
    public async Task DeleteUrlRewriteRule_WhenNobodyIsSignedIn_DeletesTheRule()
    {
        // Arrange
        var harness = new SiteOperationsToolHarness
        {
            SignedIn = false,
        };

        using var services = harness.Build();
        var (tool, arguments) = Create(DeleteUrlRewriteRuleTool.TheName);

        // Act
        await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.Empty(harness.Rules);
    }

    [Fact]
    public async Task SaveDynamicTranslations_WhenTheCallerHoldsNoPermission_Saves()
    {
        // Arrange
        var harness = new SiteOperationsToolHarness
        {
            Authorize = (_, _) => false,
        };

        using var services = harness.Build();
        var (tool, arguments) = Create(SaveDynamicTranslationsTool.TheName);

        // Act
        await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.Single(harness.RecipeSteps);
    }

    private static (AIFunction Tool, Dictionary<string, object> Arguments) Create(string toolName)
        => toolName switch
        {
            ListBackgroundTasksTool.TheName => (new ListBackgroundTasksTool(), []),
            RunBackgroundTaskTool.TheName => (new RunBackgroundTaskTool(), new() { ["names"] = new[] { typeof(SiteOperationsToolHarness.IndexingTestBackgroundTask).FullName } }),
            ListUrlRewriteRulesTool.TheName => (new ListUrlRewriteRulesTool(), []),
            SaveUrlRewriteRuleTool.TheName => (new SaveUrlRewriteRuleTool(), new()
            {
                ["type"] = "Redirect",
                ["name"] = "Sale",
                ["pattern"] = "^sale$",
                ["substitutionPattern"] = "/offers",
            }),
            DeleteUrlRewriteRuleTool.TheName => (new DeleteUrlRewriteRuleTool(), new() { ["ids"] = new[] { SiteOperationsToolHarness.RedirectRuleId } }),
            ListDynamicTranslationsTool.TheName => (new ListDynamicTranslationsTool(), new() { ["culture"] = "fr-FR" }),
            SaveDynamicTranslationsTool.TheName => (new SaveDynamicTranslationsTool(), new()
            {
                ["culture"] = "fr-FR",
                ["translations"] = JsonNode.Parse("""[ { "context": "Content Types", "key": "Article", "value": "Article" } ]"""),
            }),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, null),
        };
}
