using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tooling.Instances;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Mcp.Deployments.Sources;
using CrestApps.OrchardCore.AI.Mcp.Deployments.Steps;
using CrestApps.OrchardCore.AI.Mcp.Handlers;
using CrestApps.OrchardCore.AI.Tools;
using CrestApps.OrchardCore.AI.Tools.Handlers;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Mcp;

/// <summary>
/// The secrets of MCP connections and HTTP tools never leave the site in a deployment plan, and an import never stores
/// one in clear text.
/// </summary>
public sealed class McpConnectionPortabilityTests
{
    [Fact]
    public async Task TheExport_KeepsTheNamesOfHeadersAndEnvironmentVariables_ButNoValue()
    {
        // Arrange
        var remote = new McpConnection { ItemId = "remote", DisplayText = "Remote", Source = McpConstants.TransportTypes.Sse };
        remote.Put(new SseMcpConnectionMetadata
        {
            Endpoint = new Uri("https://mcp.example.com/"),
            AuthenticationType = ClientAuthenticationType.CustomHeaders,
            ApiKey = "s3cret-key",
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer s3cret-header" },
        });
        var local = new McpConnection { ItemId = "local", DisplayText = "Local", Source = McpConstants.TransportTypes.StdIo };
        local.Put(new StdioMcpConnectionMetadata
        {
            Command = "server",
            EnvironmentVariables = new Dictionary<string, string> { ["API_TOKEN"] = "s3cret-variable" },
        });
        var store = new Mock<ISourceCatalog<McpConnection>>();
        store.Setup(catalog => catalog.GetAllAsync(It.IsAny<CancellationToken>())).ReturnsAsync([remote, local]);

        // Act
        var step = await RecipeRoundTrip.ExportAsync(new McpConnectionDeploymentSource(store.Object), new McpConnectionDeploymentStep { IncludeAll = true });

        // Assert
        var json = step.ToJsonString();
        Assert.DoesNotContain("s3cret", json, StringComparison.Ordinal);
        Assert.Contains("Authorization", json, StringComparison.Ordinal);
        Assert.Contains("API_TOKEN", json, StringComparison.Ordinal);
        Assert.Contains("https://mcp.example.com/", json, StringComparison.Ordinal);

        // The stored connection keeps its values.
        Assert.Equal("Bearer s3cret-header", remote.GetOrCreate<SseMcpConnectionMetadata>().AdditionalHeaders["Authorization"]);
    }

    [Fact]
    public async Task TheImport_LeavesTheCredentialsToTheHandlerThatProtectsThem()
    {
        // Arrange: CrestApps.Core's handler ran first and stored the protected key.
        var connection = new McpConnection { ItemId = "c1", DisplayText = "CRM", Source = McpConstants.TransportTypes.Sse };
        connection.Put(new SseMcpConnectionMetadata { Endpoint = new Uri("https://mcp.example.com/"), ApiKey = "protected" });
        var data = new JsonObject
        {
            [nameof(McpConnection.DisplayText)] = "CRM 2",
            [nameof(McpConnection.Properties)] = new JsonObject
            {
                [nameof(SseMcpConnectionMetadata)] = new JsonObject { [nameof(SseMcpConnectionMetadata.ApiKey)] = "clear text" },
                ["Other"] = new JsonObject { ["Value"] = "kept" },
            },
        };
        var handler = new McpConnectionHandler(new HttpContextAccessor(), Mock.Of<IClock>(), new PassThroughStringLocalizer<McpConnectionHandler>());

        // Act
        await handler.UpdatingAsync(new UpdatingContext<McpConnection>(connection, data), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("CRM 2", connection.DisplayText);
        Assert.Equal("protected", connection.GetOrCreate<SseMcpConnectionMetadata>().ApiKey);
        Assert.True(connection.Properties.ContainsKey("Other"));
    }

    [Fact]
    public void TheExportOfAnHttpTool_KeepsTheNamesOfItsHeaders_ButNoValue()
    {
        // Arrange
        var instance = new AIToolInstance { ItemId = "t1", Name = "orders", Source = HttpApiRequestToolConstants.SourceName };
        var data = new JsonObject
        {
            ["Properties"] = new JsonObject
            {
                [nameof(HttpApiRequestToolSettings)] = new JsonObject
                {
                    [nameof(HttpApiRequestToolSettings.DefaultHeaders)] = new JsonObject { ["Authorization"] = "Bearer s3cret" },
                },
            },
        };

        // Act
        new HttpApiRequestToolInstanceExportHandler().Exporting(new ExportingAIToolInstanceContext(instance, data));

        // Assert
        Assert.DoesNotContain("s3cret", data.ToJsonString(), StringComparison.Ordinal);
        Assert.Contains("Authorization", data.ToJsonString(), StringComparison.Ordinal);
    }
}
