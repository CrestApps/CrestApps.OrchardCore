using System.Text.Json.Nodes;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Core.Security;

namespace CrestApps.OrchardCore.Tests.Core.Handlers;

/// <summary>
/// Covers what a recipe does to the secret a record references.
/// </summary>
public sealed class ImportedCredentialHandlerTests
{
    [Theory]
    [InlineData("""{"Properties":{"SseMcpConnectionMetadata":{"ApiKey":"new-key"}}}""", null)]
    [InlineData("""{"Properties":{"ApiKey":"new-key"}}""", null)]
    [InlineData("""{"ApiKey":"new-key"}""", null)]
    // An exported plan leaves the credentials empty, and names the secret.
    [InlineData("""{"Properties":{"SseMcpConnectionMetadata":{"ApiKey":""}}}""", "Mcp.ApiKey")]
    [InlineData("""{"Properties":{"SseMcpConnectionMetadata":{"ApiKey":"key"},"SecretReferences":{"Names":{"ApiKey":"Mcp.ApiKey"}}}}""", "Mcp.ApiKey")]
    [InlineData("""{"DisplayText":"Renamed"}""", "Mcp.ApiKey")]
    [InlineData(null, "Mcp.ApiKey")]
    public async Task UpdatingAsync_DropsTheReferenceOnlyWhenTheDataBringsACredential(string data, string expected)
    {
        var connection = new McpConnection();
        connection.SetSecretName("ApiKey", "Mcp.ApiKey");
        connection.SetSecretName("BasicPassword", "Mcp.Password");

        await new ImportedCredentialHandler<McpConnection>().UpdatingAsync(new UpdatingContext<McpConnection>(connection, data is null ? null : JsonNode.Parse(data)), TestContext.Current.CancellationToken);

        Assert.Equal(expected, connection.GetStoredSecret("ApiKey", null).SecretName);
        Assert.Equal("Mcp.Password", connection.GetStoredSecret("BasicPassword", null).SecretName);
    }
}
