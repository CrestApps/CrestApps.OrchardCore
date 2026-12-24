using System.Text.Json.Nodes;
using CrestApps.Core;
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
    // The handlers of most records can't read a number, so it doesn't replace the secret.
    [InlineData("""{"Properties":{"SseMcpConnectionMetadata":{"ApiKey":12345678}}}""", "Mcp.ApiKey")]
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

    // Left next to the name of the secret, the old value could come back with a later recipe.
    [Fact]
    public async Task UpdatingAsync_NamingASecret_RemovesTheStoredValueAndTheOneNextToTheName()
    {
        var connection = new McpConnection();
        connection.Put(new SseMcpConnectionMetadata { ApiKey = "old-key", BasicUsername = "admin", BasicPassword = "kept" });
        connection.Properties["ApiKey"] = "old-key";
        connection.SetSecretName("ApiKey", "Mcp.ApiKey");

        var data = JsonNode.Parse("""{"Properties":{"SseMcpConnectionMetadata":{"apiKey":"never-used"},"SecretReferences":{"Names":{"ApiKey":"Mcp.ApiKey"}}}}""");

        await new ImportedCredentialHandler<McpConnection>().UpdatingAsync(new UpdatingContext<McpConnection>(connection, data), TestContext.Current.CancellationToken);

        Assert.True(connection.TryGet<SseMcpConnectionMetadata>(out var metadata));
        Assert.Null(metadata.ApiKey);
        Assert.Equal("admin", metadata.BasicUsername);
        Assert.Equal("kept", metadata.BasicPassword);
        Assert.False(connection.Properties.ContainsKey("ApiKey"));
        Assert.Equal("Mcp.ApiKey", connection.GetStoredSecret("ApiKey", null).SecretName);
        Assert.DoesNotContain("never-used", data.ToJsonString(), StringComparison.Ordinal);
    }
}
