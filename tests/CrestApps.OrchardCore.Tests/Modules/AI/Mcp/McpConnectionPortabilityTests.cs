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
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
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

    // The recipe names no secret for the new server, so the one of the old server must not be sent there.
    [Theory]
    [InlineData("https://MCP.example.com/other", "https://sso.example.com/token", false, "Crm.Secret")]
    [InlineData("https://elsewhere.example.net/", "https://sso.example.com/token", false, null)]
    [InlineData("https://mcp.example.com/", "https://elsewhere.example.net/token", false, null)]
    [InlineData("https://elsewhere.example.net/", "https://sso.example.com/token", true, "Crm.Secret")]
    public async Task TheImport_KeepsANamedSecretOnItsServer(string endpoint, string tokenEndpoint, bool isNamedAgain, string expected)
    {
        // Arrange
        var connection = new McpConnection { ItemId = "c1", DisplayText = "CRM", Source = McpConstants.TransportTypes.Sse };
        connection.Put(CreateMetadata("https://mcp.example.com/", "https://sso.example.com/token"));
        connection.SetSecretName(nameof(SseMcpConnectionMetadata.OAuth2ClientSecret), "Crm.Secret");
        var properties = new JsonObject { [nameof(SseMcpConnectionMetadata)] = new JsonObject { [nameof(SseMcpConnectionMetadata.Endpoint)] = endpoint } };

        if (isNamedAgain)
        {
            properties["SecretReferences"] = JsonNode.Parse("""{ "Names": { "OAuth2ClientSecret": "Crm.Secret" } }""");
        }

        var data = new JsonObject { [nameof(McpConnection.Properties)] = properties };
        var handler = new McpConnectionHandler(new HttpContextAccessor(), Mock.Of<IClock>(), NullLogger<McpConnectionHandler>.Instance, new PassThroughStringLocalizer<McpConnectionHandler>());

        // Act: CrestApps.Core's handler runs in between and copies the address of the recipe.
        await handler.LoadedAsync(new LoadedContext<McpConnection>(connection), TestContext.Current.CancellationToken);
        connection.Put(CreateMetadata(endpoint, tokenEndpoint));
        await handler.UpdatingAsync(new UpdatingContext<McpConnection>(connection, data), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, connection.GetStoredSecret(nameof(SseMcpConnectionMetadata.OAuth2ClientSecret), null).SecretName);
    }

    // The first recipe turns authentication off, which clears the token endpoint; the second one signs in at another.
    [Fact]
    public async Task TheImport_ForgetsANamedSecretTheConnectionNoLongerSignsInWith()
    {
        // Arrange
        var connection = new McpConnection { ItemId = "c1", DisplayText = "CRM", Source = McpConstants.TransportTypes.Sse };
        connection.Put(CreateMetadata("https://mcp.example.com/", "https://sso.example.com/token"));
        connection.SetSecretName(nameof(SseMcpConnectionMetadata.OAuth2ClientSecret), "Crm.Secret");
        var handler = new McpConnectionHandler(new HttpContextAccessor(), Mock.Of<IClock>(), NullLogger<McpConnectionHandler>.Instance, new PassThroughStringLocalizer<McpConnectionHandler>());
        var data = new JsonObject { [nameof(McpConnection.Properties)] = new JsonObject { [nameof(SseMcpConnectionMetadata)] = new JsonObject { ["AuthenticationType"] = "Anonymous" } } };

        // Act
        await handler.LoadedAsync(new LoadedContext<McpConnection>(connection), TestContext.Current.CancellationToken);
        connection.Put(new SseMcpConnectionMetadata { Endpoint = new Uri("https://mcp.example.com/") });
        await handler.UpdatingAsync(new UpdatingContext<McpConnection>(connection, data), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(connection.GetStoredSecret(nameof(SseMcpConnectionMetadata.OAuth2ClientSecret), null).SecretName);
    }

    // A name left behind by an earlier version, beside another way to sign in.
    [Fact]
    public async Task TheImport_DoesNotSendALeftoverSecretToTheFirstTokenEndpoint()
    {
        // Arrange
        var connection = new McpConnection { ItemId = "c1", DisplayText = "CRM", Source = McpConstants.TransportTypes.Sse };
        connection.Put(new SseMcpConnectionMetadata { Endpoint = new Uri("https://mcp.example.com/") });
        connection.SetSecretName(nameof(SseMcpConnectionMetadata.OAuth2ClientSecret), "Crm.Secret");
        var handler = new McpConnectionHandler(new HttpContextAccessor(), Mock.Of<IClock>(), NullLogger<McpConnectionHandler>.Instance, new PassThroughStringLocalizer<McpConnectionHandler>());
        var data = new JsonObject { [nameof(McpConnection.Properties)] = new JsonObject { [nameof(SseMcpConnectionMetadata)] = new JsonObject { ["AuthenticationType"] = "OAuth2ClientCredentials" } } };

        // Act
        await handler.LoadedAsync(new LoadedContext<McpConnection>(connection), TestContext.Current.CancellationToken);
        connection.Put(CreateMetadata("https://mcp.example.com/", "https://elsewhere.example.net/token"));
        await handler.UpdatingAsync(new UpdatingContext<McpConnection>(connection, data), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(connection.GetStoredSecret(nameof(SseMcpConnectionMetadata.OAuth2ClientSecret), null).SecretName);
    }

    private static SseMcpConnectionMetadata CreateMetadata(string endpoint, string tokenEndpoint)
        => new()
        {
            Endpoint = new Uri(endpoint),
            AuthenticationType = ClientAuthenticationType.OAuth2ClientCredentials,
            OAuth2TokenEndpoint = tokenEndpoint,
            OAuth2ClientId = "crm",
        };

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
        var handler = new McpConnectionHandler(new HttpContextAccessor(), Mock.Of<IClock>(), NullLogger<McpConnectionHandler>.Instance, new PassThroughStringLocalizer<McpConnectionHandler>());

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
