using System.Text.Json.Nodes;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.A2A.Services;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.A2A.Handlers;
using CrestApps.OrchardCore.AI.Mcp.Handlers;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Recipes;

/// <summary>
/// A recipe that names a secret for one credential of an MCP or A2A connection keeps the secrets of the others, such as the
/// one that holds the password of a client certificate.
/// </summary>
public sealed class ConnectionSecretReferencesTests
{
    private const string Recipe = """{"Properties":{"SecretReferences":{"Names":{"OAuth2ClientCertificate":"New.Certificate","ApiKey":""}}}}""";

    [Fact]
    public async Task McpConnection_NamingOneSecret_KeepsTheOthers()
    {
        var connection = new McpConnection();
        SetSecrets(connection);

        var handler = new McpConnectionHandler(new HttpContextAccessor(), new StubClock(), NullLogger<McpConnectionHandler>.Instance, new PassThroughStringLocalizer<McpConnectionHandler>());

        await handler.UpdatingAsync(new UpdatingContext<McpConnection>(connection, JsonNode.Parse(Recipe)), TestContext.Current.CancellationToken);

        AssertSecrets(connection);
    }

    [Fact]
    public async Task A2AConnection_NamingOneSecret_KeepsTheOthers()
    {
        var connection = new A2AConnection();
        SetSecrets(connection);

        var handler = new A2AConnectionHandler(new HttpContextAccessor(), Mock.Of<IA2AAgentCardCacheService>(), new StubClock(), new PassThroughStringLocalizer<A2AConnectionHandler>(), NullLogger<A2AConnectionHandler>.Instance);

        await handler.UpdatingAsync(new UpdatingContext<A2AConnection>(connection, JsonNode.Parse(Recipe)), TestContext.Current.CancellationToken);

        AssertSecrets(connection);
    }

    private static void SetSecrets(CrestApps.Core.ExtensibleEntity connection)
    {
        connection.SetSecretName("OAuth2ClientCertificate", "Old.Certificate");
        connection.SetSecretName("OAuth2ClientCertificatePassword", "Certificate.Password");
        connection.SetSecretName("ApiKey", "Old.ApiKey");
    }

    private static void AssertSecrets(CrestApps.Core.ExtensibleEntity connection)
    {
        Assert.Equal("New.Certificate", connection.GetStoredSecret("OAuth2ClientCertificate", null).SecretName);
        Assert.Equal("Certificate.Password", connection.GetStoredSecret("OAuth2ClientCertificatePassword", null).SecretName);

        // An empty name removes the reference.
        Assert.Null(connection.GetStoredSecret("ApiKey", null).SecretName);
    }
}
