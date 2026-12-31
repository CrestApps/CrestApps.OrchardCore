namespace CrestApps.OrchardCore.Commerce.IntegrationTests.Mcp;

/// <summary>
/// Shares one site with an MCP server between the test classes.
/// </summary>
[CollectionDefinition(Name)]
public sealed class McpSiteCollection : ICollectionFixture<McpSiteFixture>
{
    /// <summary>
    /// The name of the collection.
    /// </summary>
    public const string Name = "MCP site";
}
