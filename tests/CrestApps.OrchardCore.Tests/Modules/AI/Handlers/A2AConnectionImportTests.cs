using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.A2A.Services;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.A2A;
using CrestApps.OrchardCore.AI.A2A.Handlers;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Handlers;

/// <summary>
/// Importing an A2A connection again keeps the credentials the data leaves out, but never for another server.
/// </summary>
public sealed class A2AConnectionImportTests
{
    private const string Endpoint = "https://agents.example.com/a2a";

    private readonly EphemeralDataProtectionProvider _protection = new();

    [Theory]
    [InlineData("""{ "AuthenticationType": "ApiKey", "ApiKeyHeaderName": "X-Key" }""")]
    [InlineData("""{ "AuthenticationType": "ApiKey", "ApiKeyHeaderName": "X-Key", "ApiKey": "" }""")]
    [InlineData("""{ "AuthenticationType": "ApiKey", "ApiKeyHeaderName": "X-Key", "ApiKey": null }""")]
    public async Task ImportAgain_WithoutTheApiKey_KeepsTheStoredOne(string metadata)
    {
        // Arrange
        var connection = CreateConnection(new A2AConnectionMetadata { AuthenticationType = ClientAuthenticationType.ApiKey, ApiKey = Protect("stored-key") });

        // Act
        var result = await ImportAsync(connection, Endpoint, metadata);

        // Assert
        var saved = connection.GetOrCreate<A2AConnectionMetadata>();
        Assert.True(result.Succeeded);
        Assert.Equal(ClientAuthenticationType.ApiKey, saved.AuthenticationType);
        Assert.Equal("X-Key", saved.ApiKeyHeaderName);
        Assert.Equal("stored-key", Unprotect(saved.ApiKey));
    }

    [Fact]
    public async Task ImportAgain_WithTheEndpointOnTheSameServer_KeepsTheStoredPassword()
    {
        // Arrange
        var connection = CreateConnection(new A2AConnectionMetadata { AuthenticationType = ClientAuthenticationType.Basic, BasicUsername = "reader", BasicPassword = Protect("stored-password") });

        // Act
        var result = await ImportAsync(connection, "https://agents.example.com/other", """{ "AuthenticationType": "Basic", "BasicUsername": "reader" }""");

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal("https://agents.example.com/other", connection.Endpoint);
        Assert.Equal("stored-password", Unprotect(connection.GetOrCreate<A2AConnectionMetadata>().BasicPassword));
    }

    [Fact]
    public async Task ImportAgain_WithANewApiKey_StoresItProtected()
    {
        // Arrange
        var connection = CreateConnection(new A2AConnectionMetadata { AuthenticationType = ClientAuthenticationType.ApiKey, ApiKey = Protect("stored-key") });

        // Act
        var result = await ImportAsync(connection, "https://other.example.com/a2a", """{ "AuthenticationType": "ApiKey", "ApiKey": "new-key" }""");

        // Assert
        var saved = connection.GetOrCreate<A2AConnectionMetadata>();
        Assert.True(result.Succeeded);
        Assert.Equal("https://other.example.com/a2a", connection.Endpoint);
        Assert.NotEqual("new-key", saved.ApiKey);
        Assert.Equal("new-key", Unprotect(saved.ApiKey));
    }

    [Theory]
    [InlineData("""{ "AuthenticationType": "ApiKey", "ApiKey": "" }""")]
    [InlineData(null)]
    public async Task ImportAgain_ThatMovesToAnotherServer_DropsTheStoredKeyAndAsksForIt(string metadata)
    {
        // Arrange
        var connection = CreateConnection(new A2AConnectionMetadata { AuthenticationType = ClientAuthenticationType.ApiKey, ApiKey = Protect("stored-key") });

        // Act
        var result = await ImportAsync(connection, "https://other.example.com/a2a", metadata);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, error => error.ErrorMessage.Contains("enter this credential again", StringComparison.Ordinal));
        Assert.Null(connection.GetOrCreate<A2AConnectionMetadata>().ApiKey);
    }

    /// <summary>
    /// Verifies that a secret the connection names stays with its server too, unless the import names it again.
    /// </summary>
    [Theory]
    [InlineData("https://other.example.com/a2a", false, null)]
    [InlineData("https://other.example.com/a2a", true, "Agents.ApiKey")]
    [InlineData("https://agents.example.com/other", false, "Agents.ApiKey")]
    public async Task ImportAgain_KeepsANamedSecretOnItsServer(string endpoint, bool isNamedAgain, string expected)
    {
        // Arrange
        var connection = CreateConnection(new A2AConnectionMetadata { AuthenticationType = ClientAuthenticationType.ApiKey });
        connection.SetSecretName(nameof(A2AConnectionMetadata.ApiKey), "Agents.ApiKey");
        var data = new JsonObject { [nameof(A2AConnection.Endpoint)] = endpoint };

        if (isNamedAgain)
        {
            data[nameof(A2AConnection.Properties)] = JsonNode.Parse("""{ "SecretReferences": { "Names": { "ApiKey": "Agents.ApiKey" } } }""");
        }

        // Act
        var result = await ImportAsync(connection, data);

        // Assert
        Assert.Equal(expected, connection.GetStoredSecret(nameof(A2AConnectionMetadata.ApiKey), null).SecretName);
        Assert.Equal(expected is not null, result.Succeeded);
    }

    [Fact]
    public async Task ImportAgain_ThatMovesTheTokenEndpoint_DropsTheStoredClientSecret()
    {
        // Arrange
        var connection = CreateConnection(new A2AConnectionMetadata
        {
            AuthenticationType = ClientAuthenticationType.OAuth2ClientCredentials,
            OAuth2TokenEndpoint = "https://login.example.com/token",
            OAuth2ClientId = "client",
            OAuth2ClientSecret = Protect("stored-secret"),
        });

        // Act
        var result = await ImportAsync(connection, Endpoint, """{ "AuthenticationType": "OAuth2ClientCredentials", "OAuth2TokenEndpoint": "https://elsewhere.example.com/token", "OAuth2ClientId": "client" }""");

        // Assert
        Assert.False(result.Succeeded);
        Assert.Null(connection.GetOrCreate<A2AConnectionMetadata>().OAuth2ClientSecret);
    }

    [Theory]
    [InlineData(Endpoint, "Bearer stored")]
    [InlineData("https://other.example.com/a2a", "")]
    public async Task ImportAgain_WithABlankHeader_KeepsItsValueOnlyForTheSameServer(string endpoint, string expected)
    {
        // Arrange
        var connection = CreateConnection(new A2AConnectionMetadata
        {
            AuthenticationType = ClientAuthenticationType.CustomHeaders,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer stored" },
        });

        // Act
        var result = await ImportAsync(connection, endpoint, """{ "AuthenticationType": "CustomHeaders", "AdditionalHeaders": { "Authorization": "", "X-Site": "docs" } }""");

        // Assert
        var headers = connection.GetOrCreate<A2AConnectionMetadata>().AdditionalHeaders;
        Assert.Equal(expected.Length > 0, result.Succeeded);
        Assert.Equal(expected, headers["Authorization"]);
        Assert.Equal("docs", headers["X-Site"]);
    }

    // Whoever has the encrypted text, such as from an old export, may not know the key it stands for.
    [Theory]
    [InlineData("https://other.example.com/a2a", true, null)]
    [InlineData("https://other.example.com/a2a", false, null)]
    [InlineData(Endpoint, true, "stored-key")]
    [InlineData(Endpoint, false, "stored-key")]
    public async Task ImportAgain_WithEncryptedText_NeverSendsItToAnotherServer(string endpoint, bool isItsOwn, string expected)
    {
        // Arrange
        var stored = Protect("stored-key");
        var connection = CreateConnection(new A2AConnectionMetadata { AuthenticationType = ClientAuthenticationType.ApiKey, ApiKey = stored });
        var brought = isItsOwn ? stored : Protect("key-of-another-connection");

        // Act
        var result = await ImportAsync(connection, endpoint, $$"""{ "AuthenticationType": "ApiKey", "ApiKey": "{{brought}}" }""");

        // Assert
        Assert.Equal(expected is not null, result.Succeeded);
        Assert.Equal(expected, Unprotect(connection.GetOrCreate<A2AConnectionMetadata>().ApiKey));
    }

    [Fact]
    public async Task ImportAgain_KeepsWhoMayUseTheConnection()
    {
        // Arrange
        var connection = CreateConnection(new A2AConnectionMetadata());
        var data = new JsonObject
        {
            [nameof(A2AConnection.Properties)] = new JsonObject { ["A2AConnectionAccessMetadata"] = new JsonObject { ["Callers"] = "SignedInUsers" } },
        };

        // Act
        await ImportAsync(connection, data);

        // Assert
        Assert.True(connection.Properties.ContainsKey("A2AConnectionAccessMetadata"));
        Assert.Equal(Endpoint, connection.Endpoint);
    }

    // The first recipe signs in another way and already writes the other token endpoint; the second one switches back.
    [Theory]
    [InlineData("Anonymous")]
    [InlineData("ApiKey")]
    public async Task ImportTwice_DoesNotSendANamedSecretToAnotherTokenEndpoint(string authenticationType)
    {
        // Arrange
        var connection = CreateConnection(new A2AConnectionMetadata
        {
            AuthenticationType = ClientAuthenticationType.OAuth2ClientCredentials,
            OAuth2TokenEndpoint = "https://sso.example.com/token",
            OAuth2ClientId = "client",
        });
        connection.SetSecretName(nameof(A2AConnectionMetadata.OAuth2ClientSecret), "Agents.Secret");

        // Act
        await ImportAsync(connection, Endpoint, $$"""{ "AuthenticationType": "{{authenticationType}}", "ApiKey": "other-key", "OAuth2TokenEndpoint": "https://elsewhere.example.net/token" }""");
        await ImportAsync(connection, Endpoint, """{ "AuthenticationType": "OAuth2ClientCredentials", "OAuth2TokenEndpoint": "https://elsewhere.example.net/token", "OAuth2ClientId": "client" }""");

        // Assert
        Assert.Null(connection.GetStoredSecret(nameof(A2AConnectionMetadata.OAuth2ClientSecret), null).SecretName);
    }

    // The import reads "Properties" in this letter case only, so the name it brings is never merged. It must not count as
    // one that was given either, or the old secret would go to the new server.
    [Fact]
    public async Task ImportAgain_IgnoresANameTheConnectionDoesNotGet()
    {
        // Arrange
        var connection = CreateConnection(new A2AConnectionMetadata { AuthenticationType = ClientAuthenticationType.ApiKey });
        connection.SetSecretName(nameof(A2AConnectionMetadata.ApiKey), "Agents.ApiKey");
        var data = new JsonObject
        {
            [nameof(A2AConnection.Endpoint)] = "https://other.example.com/a2a",
            ["properties"] = JsonNode.Parse("""{ "SecretReferences": { "Names": { "ApiKey": "Other.ApiKey" } } }"""),
        };

        // Act
        var result = await ImportAsync(connection, data);

        // Assert
        Assert.Null(connection.GetStoredSecret(nameof(A2AConnectionMetadata.ApiKey), null).SecretName);
        Assert.False(result.Succeeded);
    }

    // The recipe gives the credential of the new server: a secret, in place of the stored value.
    [Fact]
    public async Task ImportAgain_MovesFromAStoredValueToANamedSecret()
    {
        // Arrange
        var connection = CreateConnection(new A2AConnectionMetadata { AuthenticationType = ClientAuthenticationType.ApiKey, ApiKey = Protect("stored-key") });
        var data = new JsonObject
        {
            [nameof(A2AConnection.Endpoint)] = "https://other.example.com/a2a",
            [nameof(A2AConnection.Properties)] = JsonNode.Parse("""{ "SecretReferences": { "Names": { "ApiKey": "Agents.ApiKey" } } }"""),
        };

        // Act
        var result = await ImportAsync(connection, data);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal("https://other.example.com/a2a", connection.Endpoint);
        Assert.Null(connection.GetOrCreate<A2AConnectionMetadata>().ApiKey);
        Assert.Equal("Agents.ApiKey", connection.GetStoredSecret(nameof(A2AConnectionMetadata.ApiKey), null).SecretName);
    }

    private Task<ValidationResultDetails> ImportAsync(A2AConnection connection, string endpoint, string metadata)
    {
        var data = new JsonObject
        {
            [nameof(A2AConnection.DisplayText)] = "Agents",
            [nameof(A2AConnection.Endpoint)] = endpoint,
        };

        if (metadata is not null)
        {
            data[nameof(A2AConnection.Properties)] = new JsonObject { [nameof(A2AConnectionMetadata)] = JsonNode.Parse(metadata) };
        }

        return ImportAsync(connection, data);
    }

    // The handlers run in the order the module registers them.
    private async Task<ValidationResultDetails> ImportAsync(A2AConnection connection, JsonObject data)
    {
        var options = new ImportedSecretOptions<A2AConnection>();
        options.DataProtectionPurposes[nameof(A2AConnectionMetadata)] = A2AConstants.DataProtectionPurpose;

        ICatalogEntryHandler<A2AConnection>[] handlers =
        [
            new ImportedSecretProtectionHandler<A2AConnection>(_protection, Options.Create(options), NullLogger<ImportedSecretProtectionHandler<A2AConnection>>.Instance),
            new A2AConnectionHandler(new HttpContextAccessor(), Mock.Of<IA2AAgentCardCacheService>(), Mock.Of<IClock>(), RecipeRoundTrip.Localizer<A2AConnectionHandler>(), NullLogger<A2AConnectionHandler>.Instance),
        ];

        foreach (var handler in handlers)
        {
            await handler.UpdatingAsync(new UpdatingContext<A2AConnection>(connection, data), TestContext.Current.CancellationToken);
        }

        var validating = new ValidatingContext<A2AConnection>(connection);

        foreach (var handler in handlers)
        {
            await handler.ValidatingAsync(validating, TestContext.Current.CancellationToken);
        }

        return validating.Result;
    }

    private static A2AConnection CreateConnection(A2AConnectionMetadata metadata)
    {
        var connection = new A2AConnection { ItemId = "c1", DisplayText = "Agents", Endpoint = Endpoint };
        connection.Put(metadata);

        return connection;
    }

    private string Protect(string value)
        => _protection.ProtectSetting(A2AConstants.DataProtectionPurpose, value);

    private string Unprotect(string value)
        => _protection.UnprotectSetting(A2AConstants.DataProtectionPurpose, value);
}
