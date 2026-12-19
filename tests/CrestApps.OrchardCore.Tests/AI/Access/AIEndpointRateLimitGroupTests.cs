using CrestApps.OrchardCore.Tests.Architecture;

namespace CrestApps.OrchardCore.Tests.AI.Access;

/// <summary>
/// The AI endpoints other programs call carry a rate-limit group, and a startup that runs only with Orchard Core's Rate
/// Limits feature gives each group its built-in limit.
/// </summary>
public sealed class AIEndpointRateLimitGroupTests
{
    [Theory]
    [InlineData("src/Modules/CrestApps.OrchardCore.AI.Mcp/Startup.cs", "AIConstants.RateLimitGroups.McpServer", "src/Modules/CrestApps.OrchardCore.AI.Mcp/Startup.cs")]
    [InlineData("src/Modules/CrestApps.OrchardCore.AI.A2A/Startup.cs", "AIConstants.RateLimitGroups.A2AHost", "src/Modules/CrestApps.OrchardCore.AI.A2A/Startup.cs")]
    [InlineData("src/Modules/CrestApps.OrchardCore.AI/Endpoints/Api/ApiAICompletionEndpoint.cs", "AIConstants.RateLimitGroups.ChatApi", "src/Modules/CrestApps.OrchardCore.AI/Startup.cs")]
    [InlineData("src/Modules/CrestApps.OrchardCore.AI.Chat/Startup.cs", "AIConstants.RateLimitGroups.ChatApi", "src/Modules/CrestApps.OrchardCore.AI/Startup.cs")]
    [InlineData("src/Modules/CrestApps.OrchardCore.AgenticCommerce/Ucp/UcpMcpEndpoints.cs", "AgenticCommerceConstants.McpRateLimitGroup", "src/Modules/CrestApps.OrchardCore.AgenticCommerce/Startup.cs")]
    [InlineData("src/Modules/CrestApps.OrchardCore.AgenticCommerce/Acp/AcpMcpEndpoints.cs", "AgenticCommerceConstants.McpRateLimitGroup", "src/Modules/CrestApps.OrchardCore.AgenticCommerce/Startup.cs")]
    public void TheEndpoint_CarriesItsGroup_AndTheGroupHasABuiltInLimitWhenRateLimitsIsOn(string endpointFile, string group, string startupFile)
    {
        // Arrange
        var root = ProjectReferenceRulesTests.FindRepositoryRoot();
        var endpoint = File.ReadAllText(Path.Combine(root, endpointFile));
        var startup = File.ReadAllText(Path.Combine(root, startupFile));

        // Assert
        Assert.Contains($".WithRateLimitGroup({group})", endpoint, StringComparison.Ordinal);
        Assert.Contains("[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]", startup, StringComparison.Ordinal);
        Assert.Contains($"options.AddGroupRateLimit(\n            {group},", startup.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }
}
