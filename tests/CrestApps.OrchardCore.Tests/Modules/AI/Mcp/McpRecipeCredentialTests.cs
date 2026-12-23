using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.A2A;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.A2A.Recipes;
using CrestApps.OrchardCore.AI.Mcp.Deployments.Sources;
using CrestApps.OrchardCore.AI.Mcp.Deployments.Steps;
using CrestApps.OrchardCore.AI.Mcp.Recipes;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;
using A2AStartup = CrestApps.OrchardCore.AI.A2A.Startup;
using FtpResourceStartup = CrestApps.OrchardCore.AI.Mcp.Resources.Ftp.Startup;
using McpClientStartup = CrestApps.OrchardCore.AI.Mcp.Startup;
using McpServerStartup = CrestApps.OrchardCore.AI.Mcp.McpServerStartup;
using SftpResourceStartup = CrestApps.OrchardCore.AI.Mcp.Resources.Sftp.Startup;
using StdIoStartup = CrestApps.OrchardCore.AI.Mcp.StdIoStartup;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Mcp;

/// <summary>
/// Imports connections and resources that carry credentials through the handlers each module registers, in the order
/// it registers them, and checks what reaches the store.
/// </summary>
public sealed class McpRecipeCredentialTests
{
    private const string ConnectionId = "4k2xq7a9m3bvt8c5d1e6f0gh2j";
    private const string ResourceId = "7m3bvt8c5d1e6f0gh2j4k2xq7a";

    [Theory]
    [InlineData("ApiKey", "ApiKey")]
    [InlineData("Basic", "BasicPassword")]
    [InlineData("OAuth2ClientCredentials", "OAuth2ClientSecret")]
    [InlineData("OAuth2PrivateKeyJwt", "OAuth2PrivateKey")]
    [InlineData("OAuth2Mtls", "OAuth2ClientCertificate")]
    [InlineData("OAuth2Mtls", "OAuth2ClientCertificatePassword")]
    public async Task McpConnectionStep_ShouldStoreAnSseCredentialProtected(string authenticationType, string field)
    {
        // Arrange
        using var site = Site.Create();
        var metadata = SseMetadata(authenticationType);
        metadata["OAuth2ClientCertificate"] = "certificate";
        metadata[field] = "clear-text-secret";

        // Act
        var errors = await site.ImportConnectionAsync(SseConnection(metadata));

        // Assert
        Assert.Empty(errors);
        var connection = Assert.Single(site.ConnectionStore.Entries);
        Assert.DoesNotContain("clear-text-secret", JsonSerializer.Serialize(connection.Properties));
        Assert.True(connection.TryGet<SseMcpConnectionMetadata>(out var stored));
        var value = (string)typeof(SseMcpConnectionMetadata).GetProperty(field).GetValue(stored);
        Assert.Equal("clear-text-secret", site.Unprotect(McpConstants.DataProtectionPurpose, value));
        Assert.Equal(new Uri("https://mcp.example.com/sse"), stored.Endpoint);
    }

    [Fact]
    public async Task McpConnectionStep_WhenAnExportIsImportedAgain_ShouldKeepTheStoredCredential()
    {
        // Arrange
        using var site = Site.Create();
        var metadata = SseMetadata("Basic");
        metadata["BasicPassword"] = "clear-password";
        await site.ImportConnectionAsync(SseConnection(metadata));
        var export = await RecipeRoundTrip.ExportAsync(
            new McpConnectionDeploymentSource(site.Services.GetRequiredService<ISourceCatalog<McpConnection>>()),
            new McpConnectionDeploymentStep { IncludeAll = true });

        // Act
        var errors = await site.RunAsync<McpConnectionStep>(export);

        // Assert
        Assert.Empty(errors);
        Assert.True(Assert.Single(site.ConnectionStore.Entries).TryGet<SseMcpConnectionMetadata>(out var stored));
        Assert.Equal("clear-password", site.Unprotect(McpConstants.DataProtectionPurpose, stored.BasicPassword));
        Assert.Equal("reader", stored.BasicUsername);
    }

    [Fact]
    public async Task McpConnectionStep_WhenAStoredConnectionIsGivenANewKey_ShouldStoreItProtected()
    {
        // Arrange
        using var site = Site.Create();
        var metadata = SseMetadata("ApiKey");
        metadata["ApiKey"] = "first-key";
        await site.ImportConnectionAsync(SseConnection(metadata));
        var rotated = SseMetadata("ApiKey");
        rotated["ApiKey"] = "second-key";

        // Act
        var errors = await site.ImportConnectionAsync(SseConnection(rotated));

        // Assert
        Assert.Empty(errors);
        Assert.True(Assert.Single(site.ConnectionStore.Entries).TryGet<SseMcpConnectionMetadata>(out var stored));
        Assert.Equal("second-key", site.Unprotect(McpConstants.DataProtectionPurpose, stored.ApiKey));
    }

    [Fact]
    public async Task McpConnectionStep_ShouldImportCustomHeadersAndOtherProperties()
    {
        // Arrange
        using var site = Site.Create();
        var metadata = SseMetadata("CustomHeaders");
        metadata["AdditionalHeaders"] = new JsonObject { ["X-Tenant"] = "docs" };
        var connection = SseConnection(metadata);
        connection["Properties"]["CustomMetadata"] = new JsonObject { ["Note"] = "kept" };

        // Act
        var errors = await site.ImportConnectionAsync(connection);

        // Assert
        Assert.Empty(errors);
        var entry = Assert.Single(site.ConnectionStore.Entries);
        Assert.True(entry.TryGet<SseMcpConnectionMetadata>(out var stored));
        Assert.Equal("docs", stored.AdditionalHeaders["X-Tenant"]);
        Assert.Contains("kept", JsonSerializer.Serialize(entry.Properties["CustomMetadata"]));
    }

    [Fact]
    public async Task McpConnectionStep_ShouldImportAStandardInputConnection()
    {
        // Arrange
        using var site = Site.Create();
        var connection = new JsonObject
        {
            ["ItemId"] = ConnectionId,
            ["Source"] = McpConstants.TransportTypes.StdIo,
            ["DisplayText"] = "Local tools",
            ["Properties"] = new JsonObject
            {
                [nameof(StdioMcpConnectionMetadata)] = new JsonObject
                {
                    ["Command"] = "npx",
                    ["Arguments"] = new JsonArray("-y", "server"),
                    ["WorkingDirectory"] = "tools",
                    ["EnvironmentVariables"] = new JsonObject { ["MODE"] = "test" },
                },
            },
        };

        // Act
        var errors = await site.ImportConnectionAsync(connection);

        // Assert
        Assert.Empty(errors);
        Assert.True(Assert.Single(site.ConnectionStore.Entries).TryGet<StdioMcpConnectionMetadata>(out var stored));
        Assert.Equal("npx", stored.Command);
        Assert.Equal(["-y", "server"], stored.Arguments);
        Assert.Equal("tools", stored.WorkingDirectory);
        Assert.Equal("test", stored.EnvironmentVariables["MODE"]);
    }

    [Fact]
    public async Task A2AConnectionStep_ShouldStoreACredentialProtected()
    {
        // Arrange
        using var site = Site.Create();
        var step = new JsonObject
        {
            ["name"] = A2AConnectionStep.StepKey,
            ["Connections"] = new JsonArray(new JsonObject
            {
                ["ItemId"] = ConnectionId,
                ["DisplayText"] = "Agents",
                ["Endpoint"] = "https://agents.example.com",
                ["Properties"] = new JsonObject
                {
                    [nameof(A2AConnectionMetadata)] = new JsonObject
                    {
                        ["AuthenticationType"] = "ApiKey",
                        ["ApiKey"] = "clear-api-key",
                    },
                },
            }),
        };

        // Act
        var errors = await site.RunAsync<A2AConnectionStep>(step);

        // Assert
        Assert.Empty(errors);
        var connection = Assert.Single(site.A2AConnections.Entries);
        Assert.DoesNotContain("clear-api-key", JsonSerializer.Serialize(connection.Properties));
        Assert.True(connection.TryGet<A2AConnectionMetadata>(out var stored));
        Assert.Equal("clear-api-key", site.Unprotect(A2AConstants.DataProtectionPurpose, stored.ApiKey));
    }

    [Fact]
    public async Task McpResourceStep_ShouldImportAnFtpConnectionWithItsPasswordProtected()
    {
        // Arrange
        using var site = Site.Create();

        // Act
        var errors = await site.ImportResourceAsync(FtpResource("clear-password"));

        // Assert
        Assert.Empty(errors);
        var resource = Assert.Single(site.ResourceStore.Entries);
        Assert.DoesNotContain("clear-password", JsonSerializer.Serialize(resource.Properties));
        Assert.True(resource.TryGet<FtpConnectionMetadata>(out var stored));
        Assert.Equal("ftp.example.com", stored.Host);
        Assert.Equal(2121, stored.Port);
        Assert.Equal("reader", stored.Username);
        Assert.Equal("clear-password", site.Unprotect(FtpResourceConstants.DataProtectionPurpose, stored.Password));
    }

    [Fact]
    public async Task McpResourceStep_ShouldImportAnSftpConnectionWithItsSecretsProtected()
    {
        // Arrange
        using var site = Site.Create();
        var resource = Resource(SftpResourceConstants.Type, nameof(SftpConnectionMetadata), new JsonObject
        {
            ["Host"] = "sftp.example.com",
            ["Username"] = "reader",
            ["Password"] = "clear-password",
            ["PrivateKey"] = "clear-private-key",
            ["Passphrase"] = "clear-passphrase",
            ["ProxyPassword"] = "clear-proxy-password",
        });

        // Act
        var errors = await site.ImportResourceAsync(resource);

        // Assert
        Assert.Empty(errors);
        var entry = Assert.Single(site.ResourceStore.Entries);
        Assert.DoesNotContain("clear-", JsonSerializer.Serialize(entry.Properties));
        Assert.True(entry.TryGet<SftpConnectionMetadata>(out var stored));
        Assert.Equal("sftp.example.com", stored.Host);
        Assert.Equal("clear-password", site.Unprotect(SftpResourceConstants.DataProtectionPurpose, stored.Password));
        Assert.Equal("clear-private-key", site.Unprotect(SftpResourceConstants.DataProtectionPurpose, stored.PrivateKey));
        Assert.Equal("clear-passphrase", site.Unprotect(SftpResourceConstants.DataProtectionPurpose, stored.Passphrase));
        Assert.Equal("clear-proxy-password", site.Unprotect(SftpResourceConstants.DataProtectionPurpose, stored.ProxyPassword));
    }

    [Fact]
    public async Task McpResourceStep_WhenAnExportIsImportedAgain_ShouldKeepTheStoredPassword()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportResourceAsync(FtpResource("clear-password"));
        var export = await RecipeRoundTrip.ExportAsync(
            new McpResourceDeploymentSource(
                site.Services.GetRequiredService<ICatalog<McpResource>>(),
                site.Services.GetServices<IMcpResourceHandler>(),
                NullLogger<McpResourceDeploymentSource>.Instance),
            new McpResourceDeploymentStep { IncludeAll = true });
        export["Resources"][0]["Properties"][nameof(FtpConnectionMetadata)]["Username"] = "writer";

        // Act
        var errors = await site.RunAsync<McpResourceStep>(export);

        // Assert
        Assert.Empty(errors);
        Assert.True(Assert.Single(site.ResourceStore.Entries).TryGet<FtpConnectionMetadata>(out var stored));
        Assert.Equal("writer", stored.Username);
        Assert.Equal("clear-password", site.Unprotect(FtpResourceConstants.DataProtectionPurpose, stored.Password));
    }

    [Fact]
    public async Task McpResourceStep_WhenAStoredResourceIsGivenANewPassword_ShouldStoreItProtected()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportResourceAsync(FtpResource("first-password"));

        // Act
        var errors = await site.ImportResourceAsync(FtpResource("second-password"));

        // Assert
        Assert.Empty(errors);
        var resource = Assert.Single(site.ResourceStore.Entries);
        Assert.DoesNotContain("second-password", JsonSerializer.Serialize(resource.Properties));
        Assert.True(resource.TryGet<FtpConnectionMetadata>(out var stored));
        Assert.Equal("second-password", site.Unprotect(FtpResourceConstants.DataProtectionPurpose, stored.Password));
    }

    [Fact]
    public async Task McpResourceStep_WhenNoFeatureProtectsTheConnection_ShouldNotStoreItsSecrets()
    {
        // Arrange
        using var site = Site.Create(withFileTransfer: false);

        // Act
        await site.ImportResourceAsync(FtpResource("clear-password"));

        // Assert
        var resource = Assert.Single(site.ResourceStore.Entries);
        Assert.DoesNotContain("clear-password", JsonSerializer.Serialize(resource.Properties));
    }

    [Theory]
    [InlineData("https://other.example.com/sse", null)]
    [InlineData("https://mcp.example.com:8443/sse", null)]
    [InlineData("http://mcp.example.com/sse", null)]
    [InlineData("https://MCP.example.com/v2/sse", "clear-api-key")]
    public async Task McpConnectionStep_WhenTheEndpointChanges_ShouldKeepTheCredentialOnTheSameServerOnly(string endpoint, string expected)
    {
        // Arrange
        using var site = Site.Create();
        var metadata = SseMetadata("ApiKey");
        metadata["ApiKey"] = "clear-api-key";
        await site.ImportConnectionAsync(SseConnection(metadata));
        var moved = SseMetadata("ApiKey");
        moved["Endpoint"] = endpoint;

        // Act
        var errors = await site.ImportConnectionAsync(SseConnection(moved));

        // Assert
        Assert.Equal(expected is null, errors.Count > 0);
        Assert.True(Assert.Single(site.ConnectionStore.Entries).TryGet<SseMcpConnectionMetadata>(out var stored));
        Assert.Equal(new Uri(endpoint), stored.Endpoint);
        Assert.Equal(expected, stored.ApiKey is null ? null : site.Unprotect(McpConstants.DataProtectionPurpose, stored.ApiKey));
    }

    [Theory]
    [InlineData("https://other.example.com/token")]
    [InlineData(null)]
    public async Task McpConnectionStep_WhenTheTokenEndpointChanges_ShouldNotKeepTheClientSecret(string tokenEndpoint)
    {
        // Arrange
        using var site = Site.Create();
        var metadata = SseMetadata("OAuth2ClientCredentials");
        metadata["OAuth2ClientSecret"] = "clear-client-secret";
        await site.ImportConnectionAsync(SseConnection(metadata));
        var moved = SseMetadata("OAuth2ClientCredentials");
        moved["OAuth2TokenEndpoint"] = tokenEndpoint;

        // Act
        await site.ImportConnectionAsync(SseConnection(moved));

        // Assert
        Assert.True(Assert.Single(site.ConnectionStore.Entries).TryGet<SseMcpConnectionMetadata>(out var stored));
        Assert.Null(stored.OAuth2ClientSecret);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("Mcp.NewKey", "Mcp.NewKey")]
    public async Task McpConnectionStep_WhenTheEndpointChanges_ShouldOnlyUseASecretTheRecipeNames(string named, string expected)
    {
        // Arrange
        using var site = Site.Create();
        var connection = new McpConnection { ItemId = ConnectionId, Source = McpConstants.TransportTypes.Sse, DisplayText = "Documentation" };
        connection.Put(SseMetadata("ApiKey").Deserialize<SseMcpConnectionMetadata>(ExtensibleEntityExtensions.JsonSerializerOptions));
        connection.SetSecretName("ApiKey", "Mcp.ApiKey");
        site.ConnectionStore.Entries.Add(connection);
        var moved = SseMetadata("ApiKey");
        moved["Endpoint"] = "https://other.example.com/sse";
        var update = SseConnection(moved);

        if (named is not null)
        {
            update["Properties"]["SecretReferences"] = SecretNames("ApiKey", named);
        }

        // Act
        await site.ImportConnectionAsync(update);

        // Assert
        Assert.Equal(expected, Assert.Single(site.ConnectionStore.Entries).GetStoredSecret("ApiKey", null).SecretName);
    }

    [Fact]
    public async Task McpConnectionStep_WhenOnlyTheTitleIsSet_ShouldKeepTheSignIn()
    {
        // Arrange
        using var site = Site.Create();
        var metadata = SseMetadata("Basic");
        metadata["BasicPassword"] = "clear-password";
        await site.ImportConnectionAsync(SseConnection(metadata));

        // Act
        var errors = await site.ImportConnectionAsync(new JsonObject { ["ItemId"] = ConnectionId, ["DisplayText"] = "Renamed" });

        // Assert
        Assert.Empty(errors);
        var connection = Assert.Single(site.ConnectionStore.Entries);
        Assert.Equal("Renamed", connection.DisplayText);
        Assert.True(connection.TryGet<SseMcpConnectionMetadata>(out var stored));
        Assert.Equal("reader", stored.BasicUsername);
        Assert.Equal("clear-password", site.Unprotect(McpConstants.DataProtectionPurpose, stored.BasicPassword));
    }

    [Fact]
    public async Task McpConnectionStep_WhenNamesAreInAnotherCase_ShouldApplyTheSettings()
    {
        // Arrange
        using var site = Site.Create();
        var metadata = SseMetadata("ApiKey");
        metadata["ApiKey"] = "first-key";
        await site.ImportConnectionAsync(SseConnection(metadata));
        var update = SseConnection(null);
        update["Properties"] = new JsonObject
        {
            ["sseMcpConnectionMetadata"] = new JsonObject
            {
                ["endpoint"] = "https://mcp.example.com/v2",
                ["authenticationType"] = "ApiKey",
                ["apiKey"] = "second-key",
            },
        };

        // Act
        var errors = await site.ImportConnectionAsync(update);

        // Assert
        Assert.Empty(errors);
        var connection = Assert.Single(site.ConnectionStore.Entries);
        Assert.DoesNotContain("second-key", JsonSerializer.Serialize(connection.Properties));
        Assert.True(connection.TryGet<SseMcpConnectionMetadata>(out var stored));
        Assert.Equal(new Uri("https://mcp.example.com/v2"), stored.Endpoint);
        Assert.Equal("second-key", site.Unprotect(McpConstants.DataProtectionPurpose, stored.ApiKey));
    }

    [Theory]
    [InlineData("Host", "other.example.com", false)]
    [InlineData("Port", 2122, false)]
    [InlineData("Host", "FTP.example.com", true)]
    [InlineData("Username", "writer", true)]
    public async Task McpResourceStep_WhenTheFtpServerChanges_ShouldNotKeepThePassword(string member, object value, bool kept)
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportResourceAsync(FtpResource("clear-password"));
        var update = FtpResource("");
        update["Properties"][nameof(FtpConnectionMetadata)][member] = JsonValue.Create(value);

        // Act
        await site.ImportResourceAsync(update);

        // Assert
        Assert.True(Assert.Single(site.ResourceStore.Entries).TryGet<FtpConnectionMetadata>(out var stored));
        Assert.Equal(kept, !string.IsNullOrEmpty(stored.Password));
    }

    [Theory]
    [InlineData("Host", "other.example.com", false, true)]
    [InlineData("HostKeyFingerprint", "SHA256:other", true, true)]
    [InlineData("ProxyHost", "other.example.com", true, false)]
    [InlineData("Port", 22, true, true)]
    public async Task McpResourceStep_WhenTheSftpServerOrProxyChanges_ShouldNotKeepItsSecrets(string member, object value, bool keepsPassword, bool keepsProxyPassword)
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportResourceAsync(SftpResource("clear-password", "clear-proxy-password"));
        var update = SftpResource(null, null);
        update["Properties"][nameof(SftpConnectionMetadata)][member] = JsonValue.Create(value);

        // Act
        await site.ImportResourceAsync(update);

        // Assert
        Assert.True(Assert.Single(site.ResourceStore.Entries).TryGet<SftpConnectionMetadata>(out var stored));
        Assert.Equal(keepsPassword, !string.IsNullOrEmpty(stored.Password));
        Assert.Equal(keepsProxyPassword, !string.IsNullOrEmpty(stored.ProxyPassword));
    }

    [Fact]
    public async Task McpResourceStep_WhenTheProxyAndTheHostKeyChange_ShouldNotKeepThePassword()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportResourceAsync(SftpResource("clear-password", null));
        var update = SftpResource(null, null);
        update["Properties"][nameof(SftpConnectionMetadata)]["ProxyHost"] = "other.example.com";
        update["Properties"][nameof(SftpConnectionMetadata)]["HostKeyFingerprint"] = "SHA256:other";

        // Act
        await site.ImportResourceAsync(update);

        // Assert
        Assert.True(Assert.Single(site.ResourceStore.Entries).TryGet<SftpConnectionMetadata>(out var stored));
        Assert.True(string.IsNullOrEmpty(stored.Password));
    }

    [Fact]
    public async Task McpResourceStep_WhenTheSettingsAreClearedFirst_ShouldNotKeepTheNameOfTheSecret()
    {
        // Arrange
        using var site = Site.Create();
        var resource = SftpResource(null, null);
        resource["Properties"]["SecretReferences"] = SecretNames("Password", "Sftp.Password");
        await site.ImportResourceAsync(resource);
        var update = SftpResource(null, null);
        update["Properties"][nameof(SftpConnectionMetadata)] = null;

        // Act
        await site.ImportResourceAsync(update);

        // Assert
        Assert.Null(Assert.Single(site.ResourceStore.Entries).GetStoredSecret("Password", null).SecretName);
    }

    [Fact]
    public async Task McpResourceStep_WhenAPasswordIsANumber_ShouldStoreItProtected()
    {
        // Arrange
        using var site = Site.Create();
        var resource = FtpResource(null);
        resource["Properties"][nameof(FtpConnectionMetadata)]["Password"] = 12345678;

        // Act
        await site.ImportResourceAsync(resource);

        // Assert
        Assert.True(Assert.Single(site.ResourceStore.Entries).TryGet<FtpConnectionMetadata>(out var stored));
        Assert.Equal("12345678", site.Unprotect(FtpResourceConstants.DataProtectionPurpose, stored.Password));
    }

    [Fact]
    public async Task McpResourceStep_ShouldNotStoreASecretNoFeatureProtects()
    {
        // Arrange
        using var site = Site.Create();
        var resource = FtpResource("clear-password");
        resource["Properties"]["Password"] = "clear-top";
        resource["Properties"]["OtherMetadata"] = new JsonObject
        {
            ["Note"] = "kept",
            ["Servers"] = new JsonArray(new JsonObject { ["ApiKey"] = "clear-nested" }),
        };

        // Act
        await site.ImportResourceAsync(resource);

        // Assert
        var properties = JsonSerializer.Serialize(Assert.Single(site.ResourceStore.Entries).Properties);
        Assert.DoesNotContain("clear-", properties);
        Assert.Contains("kept", properties);
    }

    [Fact]
    public async Task McpResourceStep_ShouldMergeTheNamesOfSecrets()
    {
        // Arrange
        using var site = Site.Create();
        var resource = SftpResource(null, null);
        resource["Properties"]["SecretReferences"] = SecretNames("Password", "Sftp.Password");
        await site.ImportResourceAsync(resource);
        var update = SftpResource(null, null);
        update["Properties"]["SecretReferences"] = SecretNames("ProxyPassword", "Sftp.Proxy");

        // Act
        await site.ImportResourceAsync(update);

        // Assert
        var stored = Assert.Single(site.ResourceStore.Entries);
        Assert.Equal("Sftp.Password", stored.GetStoredSecret("Password", null).SecretName);
        Assert.Equal("Sftp.Proxy", stored.GetStoredSecret("ProxyPassword", null).SecretName);
    }

    [Fact]
    public async Task McpResourceStep_WhenTheServerChanges_ShouldNotKeepTheNameOfItsSecret()
    {
        // Arrange
        using var site = Site.Create();
        var resource = SftpResource(null, null);
        resource["Properties"]["SecretReferences"] = new JsonObject
        {
            ["Names"] = new JsonObject { ["Password"] = "Sftp.Password", ["ProxyPassword"] = "Sftp.Proxy" },
        };
        await site.ImportResourceAsync(resource);
        var update = SftpResource(null, null);
        update["Properties"][nameof(SftpConnectionMetadata)]["Host"] = "other.example.com";

        // Act
        await site.ImportResourceAsync(update);

        // Assert
        var stored = Assert.Single(site.ResourceStore.Entries);
        Assert.Null(stored.GetStoredSecret("Password", null).SecretName);
        Assert.Equal("Sftp.Proxy", stored.GetStoredSecret("ProxyPassword", null).SecretName);
    }

    private static JsonObject SecretNames(string credential, string secretName)
        => new() { ["Names"] = new JsonObject { [credential] = secretName } };

    private static JsonObject SftpResource(string password, string proxyPassword)
        => Resource(SftpResourceConstants.Type, nameof(SftpConnectionMetadata), new JsonObject
        {
            ["Host"] = "sftp.example.com",
            ["HostKeyFingerprint"] = "SHA256:first",
            ["Username"] = "reader",
            ["Password"] = password,
            ["ProxyType"] = "Http",
            ["ProxyHost"] = "proxy.example.com",
            ["ProxyPort"] = 8080,
            ["ProxyPassword"] = proxyPassword,
        });

    private static JsonObject SseMetadata(string authenticationType)
        => new()
        {
            ["Endpoint"] = "https://mcp.example.com/sse",
            ["AuthenticationType"] = authenticationType,
            ["BasicUsername"] = "reader",
            ["OAuth2TokenEndpoint"] = "https://mcp.example.com/token",
            ["OAuth2ClientId"] = "client",
        };

    private static JsonObject SseConnection(JsonObject metadata)
        => new()
        {
            ["ItemId"] = ConnectionId,
            ["Source"] = McpConstants.TransportTypes.Sse,
            ["DisplayText"] = "Documentation",
            ["Properties"] = new JsonObject { [nameof(SseMcpConnectionMetadata)] = metadata },
        };

    private static JsonObject FtpResource(string password)
        => Resource(FtpResourceConstants.Type, nameof(FtpConnectionMetadata), new JsonObject
        {
            ["Host"] = "ftp.example.com",
            ["Port"] = 2121,
            ["Username"] = "reader",
            ["Password"] = password,
        });

    private static JsonObject Resource(string source, string metadataName, JsonObject metadata)
        => new()
        {
            ["ItemId"] = ResourceId,
            ["Source"] = source,
            ["DisplayText"] = "Remote files",
            ["Resource"] = new JsonObject
            {
                ["Uri"] = $"{source}://{ResourceId}/{{path}}",
                ["Name"] = "remote-files",
            },
            ["Properties"] = new JsonObject { [metadataName] = metadata },
        };

    private sealed class Site : IDisposable
    {
        private readonly ServiceProvider _provider;
        private readonly IServiceScope _scope;

        private Site(ServiceProvider provider)
        {
            _provider = provider;
            _scope = provider.CreateScope();
        }

        public IServiceProvider Services => _scope.ServiceProvider;

        public InMemorySourceCatalog<McpConnection> ConnectionStore { get; } = new();

        public InMemorySourceCatalog<McpResource> ResourceStore { get; } = new();

        public InMemoryCatalog<A2AConnection> A2AConnections { get; } = new();

        public static Site Create(bool withFileTransfer = true)
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddLocalization();
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
            services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
            services.AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)));

            new McpClientStartup(RecipeRoundTrip.Localizer<McpClientStartup>()).ConfigureServices(services);
            new StdIoStartup(RecipeRoundTrip.Localizer<StdIoStartup>()).ConfigureServices(services);
            new McpServerStartup(RecipeRoundTrip.Localizer<McpServerStartup>()).ConfigureServices(services);
            new A2AStartup().ConfigureServices(services);

            if (withFileTransfer)
            {
                new FtpResourceStartup(RecipeRoundTrip.Localizer<FtpResourceStartup>()).ConfigureServices(services);
                new SftpResourceStartup(RecipeRoundTrip.Localizer<SftpResourceStartup>()).ConfigureServices(services);
            }

            Site site = null;

            // The stores keep their records in memory instead of YesSql; the managers and handlers are the real ones.
            services.AddSingleton<ISourceCatalog<McpConnection>>(_ => site.ConnectionStore);
            services.AddSingleton<ISourceCatalog<McpResource>>(_ => site.ResourceStore);
            services.AddSingleton<ICatalog<McpResource>>(_ => site.ResourceStore);
            services.AddSingleton<ICatalog<A2AConnection>>(_ => site.A2AConnections);
            services.AddScoped<ISourceCatalogManager<McpConnection>, SourceCatalogManager<McpConnection>>();
            services.AddScoped<ISourceCatalogManager<McpResource>, SourceCatalogManager<McpResource>>();
            services.AddScoped<ICatalogManager<A2AConnection>, CatalogManager<A2AConnection>>();

            site = new Site(services.BuildServiceProvider());

            return site;
        }

        public Task<IList<string>> ImportConnectionAsync(JsonObject connection)
            => RunAsync<McpConnectionStep>(new JsonObject
            {
                ["name"] = McpConnectionStep.StepKey,
                ["Connections"] = new JsonArray(connection),
            });

        public Task<IList<string>> ImportResourceAsync(JsonObject resource)
            => RunAsync<McpResourceStep>(new JsonObject
            {
                ["name"] = McpResourceStep.StepKey,
                ["Resources"] = new JsonArray(resource),
            });

        public async Task<IList<string>> RunAsync<TStep>(JsonObject step)
            where TStep : global::OrchardCore.Recipes.Services.IRecipeStepHandler
        {
            // Each import runs in a scope of its own, as a recipe step does.
            using var scope = _provider.CreateScope();

            return await RecipeRoundTrip.RunAsync(ActivatorUtilities.CreateInstance<TStep>(scope.ServiceProvider), step);
        }

        public string Unprotect(string purpose, string value)
            => _provider.GetRequiredService<IDataProtectionProvider>().CreateProtector(purpose).Unprotect(value);

        public void Dispose()
        {
            _scope.Dispose();
            _provider.Dispose();
        }
    }

    private sealed class InMemorySourceCatalog<T> : InMemoryCatalog<T>, ISourceCatalog<T>
        where T : CatalogItem, ISourceAwareModel
    {
        public ValueTask<IReadOnlyCollection<T>> GetAsync(string source, CancellationToken cancellationToken = default)
            => ValueTask.FromResult<IReadOnlyCollection<T>>(Entries.Where(entry => entry.Source == source).ToList());
    }
}
