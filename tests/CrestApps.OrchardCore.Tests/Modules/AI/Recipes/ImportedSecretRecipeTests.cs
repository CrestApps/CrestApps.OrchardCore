using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI.A2A;
using CrestApps.Core.AI.A2A.Models;
using CrestApps.Core.AI.Capabilities;
using CrestApps.Core.AI.DataSources;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.Core.AI.Indexing;
using CrestApps.Core.AI.Ingestion;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Services;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.A2A.Deployments;
using CrestApps.OrchardCore.AI.A2A.Recipes;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.AccessChanges;
using CrestApps.OrchardCore.AI.FileSources.Deployments;
using CrestApps.OrchardCore.AI.FileSources.Recipes;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using OrchardCore.Modules;
using A2AStartup = CrestApps.OrchardCore.AI.A2A.Startup;
using FileSourcesStartup = CrestApps.OrchardCore.AI.FileSources.Startup;
using FtpFileSourceStartup = CrestApps.OrchardCore.AI.FileSources.Ftp.Startup;
using SftpFileSourceStartup = CrestApps.OrchardCore.AI.FileSources.Sftp.Startup;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Recipes;

/// <summary>
/// Imports file sources and A2A connections that carry credentials through the handlers each module registers, in the
/// order it registers them, and checks what reaches the store.
/// </summary>
public sealed class ImportedSecretRecipeTests
{
    private const string FileSourceId = "4fs00000000000000000000001";
    private const string ConnectionId = "4k2xq7a9m3bvt8c5d1e6f0gh2j";

    [Fact]
    public async Task FileSourcesStep_ShouldStoreAnFtpPasswordProtected()
    {
        // Arrange
        using var site = Site.Create();

        // Act
        var errors = await site.ImportFileSourceAsync(FtpSource(new JsonObject { ["Password"] = "clear-password" }));

        // Assert
        Assert.Empty(errors);
        var entry = Assert.Single(site.FileSources.Entries);
        Assert.DoesNotContain("clear-password", JsonSerializer.Serialize(entry.Properties));
        Assert.True(entry.TryGet<FtpConnectionMetadata>(out var stored));
        Assert.Equal("ftp.example.com", stored.Host);
        Assert.Equal("clear-password", site.Unprotect(FtpResourceConstants.DataProtectionPurpose, stored.Password));
    }

    [Fact]
    public async Task FileSourcesStep_ShouldStoreEverySftpSecretProtected()
    {
        // Arrange
        using var site = Site.Create();
        var source = SftpSource(new JsonObject
        {
            ["Password"] = "clear-password",
            ["PrivateKey"] = "clear-private-key",
            ["Passphrase"] = "clear-passphrase",
            ["ProxyPassword"] = "clear-proxy-password",
        });

        // Act
        var errors = await site.ImportFileSourceAsync(source);

        // Assert
        Assert.Empty(errors);
        var entry = Assert.Single(site.FileSources.Entries);
        Assert.DoesNotContain("clear-", JsonSerializer.Serialize(entry.Properties));
        Assert.True(entry.TryGet<SftpConnectionMetadata>(out var stored));
        Assert.Equal("clear-password", site.Unprotect(SftpResourceConstants.DataProtectionPurpose, stored.Password));
        Assert.Equal("clear-private-key", site.Unprotect(SftpResourceConstants.DataProtectionPurpose, stored.PrivateKey));
        Assert.Equal("clear-passphrase", site.Unprotect(SftpResourceConstants.DataProtectionPurpose, stored.Passphrase));
        Assert.Equal("clear-proxy-password", site.Unprotect(SftpResourceConstants.DataProtectionPurpose, stored.ProxyPassword));
    }

    [Theory]
    [InlineData("Password")]
    [InlineData("password")]
    public async Task FileSourcesStep_WhenAStoredSourceIsGivenANewPassword_ShouldStoreItProtected(string member)
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportFileSourceAsync(FtpSource(new JsonObject { ["Password"] = "first-password" }));

        // Act
        var errors = await site.ImportFileSourceAsync(FtpSource(new JsonObject { [member] = "second-password" }));

        // Assert
        Assert.Empty(errors);
        var entry = Assert.Single(site.FileSources.Entries);
        Assert.DoesNotContain("second-password", JsonSerializer.Serialize(entry.Properties));
        Assert.True(entry.TryGet<FtpConnectionMetadata>(out var stored));
        Assert.Equal("second-password", site.Unprotect(FtpResourceConstants.DataProtectionPurpose, stored.Password));
    }

    [Fact]
    public async Task FileSourcesStep_WhenAnExportIsImportedAgain_ShouldKeepTheStoredPassword()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportFileSourceAsync(FtpSource(new JsonObject { ["Password"] = "clear-password" }));
        var export = await RecipeRoundTrip.ExportAsync(
            new FileSourcesDeploymentSource(site.Services.GetRequiredService<ISourceCatalogManager<FileSource>>()),
            new FileSourcesDeploymentStep());

        // Act
        var errors = await site.RunAsync<FileSourcesStep>(export);

        // Assert
        Assert.Empty(errors);
        Assert.True(Assert.Single(site.FileSources.Entries).TryGet<FtpConnectionMetadata>(out var stored));
        Assert.Equal("clear-password", site.Unprotect(FtpResourceConstants.DataProtectionPurpose, stored.Password));
    }

    [Fact]
    public async Task FileSourcesStep_WhenAPasswordWasStoredInClearText_ShouldProtectItOnTheNextImport()
    {
        // Arrange
        using var site = Site.Create();
        var stored = new FileSource { ItemId = FileSourceId, Source = "Ftp", DisplayText = "Remote files", AIDataSourceId = "data-source-1" };
        stored.Properties[nameof(FtpConnectionMetadata)] = new JsonObject { ["Host"] = "ftp.example.com", ["Username"] = "reader", ["Password"] = "clear-password" };
        site.FileSources.Entries.Add(stored);

        // Act
        var errors = await site.ImportFileSourceAsync(FtpSource([]));

        // Assert
        Assert.Empty(errors);
        Assert.True(Assert.Single(site.FileSources.Entries).TryGet<FtpConnectionMetadata>(out var metadata));
        Assert.Equal("clear-password", site.Unprotect(FtpResourceConstants.DataProtectionPurpose, metadata.Password));
    }

    [Fact]
    public async Task FileSourceUpdate_WhenTheDataCarriesTheStoredProtectedValue_ShouldNotProtectItAgain()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportFileSourceAsync(FtpSource(new JsonObject { ["Password"] = "clear-password" }));
        var entry = Assert.Single(site.FileSources.Entries);
        Assert.True(entry.TryGet<FtpConnectionMetadata>(out var before));
        var data = new JsonObject
        {
            ["Properties"] = new JsonObject { [nameof(FtpConnectionMetadata)] = new JsonObject { ["Password"] = before.Password } },
        };

        // Act
        await site.Services.GetRequiredService<ISourceCatalogManager<FileSource>>().UpdateAsync(entry, data, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(entry.TryGet<FtpConnectionMetadata>(out var after));
        Assert.Equal("clear-password", site.Unprotect(FtpResourceConstants.DataProtectionPurpose, after.Password));
    }

    // Whoever has encrypted text, such as from an old export, may not know the key it stands for.
    [Theory]
    [InlineData(null, null)]
    [InlineData("https://agents.example.com", "stored-key")]
    [InlineData("https://elsewhere.example.org", null)]
    public async Task A2AConnectionStep_WhenTheRecipeCarriesEncryptedText_ShouldNotStoreIt(string storedOn, string expected)
    {
        // Arrange
        using var site = Site.Create();
        var foreign = site.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(A2AConstants.DataProtectionPurpose).Protect("key-of-another-connection");

        if (storedOn is not null)
        {
            await site.ImportConnectionAsync(Connection(new JsonObject { ["ApiKey"] = "stored-key" }, endpoint: storedOn));
        }

        // Act
        await site.ImportConnectionAsync(Metadata(new JsonObject { ["apiKey"] = foreign }));

        // Assert
        Assert.Equal(expected, site.ReadStoredValue("ApiKey") is null ? null : site.ReadCredential("ApiKey"));
        Assert.Contains(site.Warnings, message => message.Contains("are encrypted in the recipe"));
    }

    [Fact]
    public async Task FileSourceUpdate_WhenTheConnectionIsNamedInAnotherCase_ShouldStoreThePasswordProtected()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportFileSourceAsync(FtpSource(new JsonObject { ["Password"] = "first-password" }));
        var entry = Assert.Single(site.FileSources.Entries);
        var data = new JsonObject
        {
            ["Properties"] = new JsonObject { ["ftpConnectionMetadata"] = new JsonObject { ["password"] = "second-password" } },
        };

        // Act
        await site.Services.GetRequiredService<ISourceCatalogManager<FileSource>>().UpdateAsync(entry, data, TestContext.Current.CancellationToken);

        // Assert
        Assert.DoesNotContain("second-password", JsonSerializer.Serialize(entry.Properties));
        Assert.True(entry.TryGet<FtpConnectionMetadata>(out var stored));
        Assert.Equal("second-password", site.Unprotect(FtpResourceConstants.DataProtectionPurpose, stored.Password));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("second-password")]
    public async Task FileSourcesStep_WhenAnUpdateMovesToAnotherServer_ShouldStoreOnlyThePasswordItBrings(string password)
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportFileSourceAsync(FtpSource(new JsonObject { ["Password"] = "first-password" }));
        var update = new JsonObject { ["Host"] = "elsewhere.example.org" };

        if (password is not null)
        {
            update["Password"] = password;
        }

        // Act
        await site.ImportFileSourceAsync(FtpSource(update));

        // Assert
        Assert.True(Assert.Single(site.FileSources.Entries).TryGet<FtpConnectionMetadata>(out var stored));
        Assert.Equal("elsewhere.example.org", stored.Host);
        Assert.Equal(password, stored.Password is null ? null : site.Unprotect(FtpResourceConstants.DataProtectionPurpose, stored.Password));
    }

    [Fact]
    public async Task FileSourcesStep_WhenNoFeatureProtectsTheConnection_ShouldNotStoreItsSecrets()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportFileSourceAsync(FtpSource(new JsonObject { ["Password"] = "clear-password" }));
        var source = FtpSource(new JsonObject { ["Password"] = "clear-password" });
        source["Properties"]["DropboxConnectionMetadata"] = new JsonObject { ["Folder"] = "/docs", ["AccessToken"] = "clear-token" };

        // Act
        var errors = await site.ImportFileSourceAsync(source);

        // Assert
        Assert.Empty(errors);
        var entry = Assert.Single(site.FileSources.Entries);
        var json = JsonSerializer.Serialize(entry.Properties);
        Assert.DoesNotContain("clear-token", json);
        Assert.Contains("/docs", json);
        var warning = Assert.Single(site.Warnings, message => message.Contains("was not stored"));
        Assert.Contains("AccessToken", warning);
        Assert.Contains("DropboxConnectionMetadata", warning);
        Assert.Contains("Remote files", warning);
        Assert.DoesNotContain("clear-token", warning);
    }

    [Theory]
    [InlineData("ApiKey")]
    [InlineData("BasicPassword")]
    [InlineData("OAuth2ClientSecret")]
    [InlineData("OAuth2PrivateKey")]
    [InlineData("OAuth2ClientCertificate")]
    [InlineData("OAuth2ClientCertificatePassword")]
    public async Task A2AConnectionStep_WhenAnUpdateLeavesACredentialOut_ShouldKeepTheStoredOne(string field)
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(new JsonObject { [field] = "clear-secret" }));

        // Act
        var errors = await site.ImportConnectionAsync(Metadata([]));

        // Assert
        Assert.Empty(errors);
        Assert.Equal("clear-secret", site.ReadCredential(field));
    }

    [Fact]
    public async Task A2AConnectionStep_WhenAnUpdateLeavesACredentialEmpty_ShouldKeepTheStoredOne()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(new JsonObject { ["ApiKey"] = "clear-secret" }));

        // Act
        var errors = await site.ImportConnectionAsync(Metadata(new JsonObject { ["ApiKey"] = string.Empty }));

        // Assert
        Assert.Empty(errors);
        Assert.Equal("clear-secret", site.ReadCredential("ApiKey"));
    }

    [Theory]
    [InlineData("A2AConnectionMetadata", "apiKey", "ApiKey")]
    [InlineData("a2aConnectionMetadata", "ApiKey", "ApiKey")]
    [InlineData("A2AConnectionMetadata", "oauth2ClientSecret", "OAuth2ClientSecret")]
    [InlineData("A2AConnectionMetadata", "BASICPASSWORD", "BasicPassword")]
    public async Task A2AConnectionStep_WhenACredentialIsNamedInAnotherCase_ShouldStoreItProtected(string metadataName, string member, string field)
    {
        // Arrange
        using var site = Site.Create();

        // Act
        var errors = await site.ImportConnectionAsync(Metadata(new JsonObject { [member] = "clear-secret" }, metadataName));

        // Assert
        Assert.Empty(errors);
        Assert.DoesNotContain("clear-secret", JsonSerializer.Serialize(Assert.Single(site.A2AConnections.Entries).Properties));
        Assert.Equal("clear-secret", site.ReadCredential(field));
    }

    [Fact]
    public async Task A2AConnectionStep_WhenAStoredConnectionIsGivenANewKeyInAnotherCase_ShouldStoreItProtected()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(new JsonObject { ["ApiKey"] = "first-key" }));

        // Act
        var errors = await site.ImportConnectionAsync(Metadata(new JsonObject { ["apiKey"] = "second-key" }));

        // Assert
        Assert.Empty(errors);
        Assert.DoesNotContain("second-key", JsonSerializer.Serialize(Assert.Single(site.A2AConnections.Entries).Properties));
        Assert.Equal("second-key", site.ReadCredential("ApiKey"));
    }

    [Fact]
    public async Task A2AConnectionStep_ShouldStoreSettingsThatAreNotCredentialsAsTheyAre()
    {
        // Arrange
        using var site = Site.Create();
        var metadata = new JsonObject
        {
            ["AuthenticationType"] = "CustomHeaders",
            ["OAuth2TokenEndpoint"] = "https://agents.example.com/token",
            ["AdditionalHeaders"] = new JsonObject { ["X-Api-Token"] = "as-sent" },
        };
        var connection = Connection(metadata);
        connection["Properties"]["SecretReferences"] = new JsonObject { ["Names"] = new JsonObject { ["ApiKey"] = "Agents.ApiKey" } };

        // Act
        var errors = await site.ImportConnectionAsync(connection);

        // Assert
        Assert.Empty(errors);
        var entry = Assert.Single(site.A2AConnections.Entries);
        Assert.True(entry.TryGet<A2AConnectionMetadata>(out var stored));
        Assert.Equal("https://agents.example.com/token", stored.OAuth2TokenEndpoint);
        Assert.Equal("as-sent", stored.AdditionalHeaders["X-Api-Token"]);
        Assert.Contains("\"Agents.ApiKey\"", JsonSerializer.Serialize(entry.Properties["SecretReferences"]));
    }

    [Fact]
    public async Task FileSourcesStep_WhenAnUpdateCarriesABlankPassword_ShouldKeepTheStoredOne()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportFileSourceAsync(FtpSource(new JsonObject { ["Password"] = "clear-password" }));

        // Act
        var errors = await site.ImportFileSourceAsync(FtpSource(new JsonObject { ["Password"] = "   " }));

        // Assert
        Assert.Empty(errors);
        Assert.True(Assert.Single(site.FileSources.Entries).TryGet<FtpConnectionMetadata>(out var stored));
        Assert.Equal("clear-password", site.Unprotect(FtpResourceConstants.DataProtectionPurpose, stored.Password));
    }

    [Fact]
    public async Task A2AConnectionStep_WhenAnUpdateCarriesABlankKey_ShouldKeepTheStoredOne()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(new JsonObject { ["ApiKey"] = "clear-secret" }));

        // Act
        var errors = await site.ImportConnectionAsync(Metadata(new JsonObject { ["ApiKey"] = "   " }));

        // Assert
        Assert.Empty(errors);
        Assert.Equal("clear-secret", site.ReadCredential("ApiKey"));
    }

    [Fact]
    public async Task A2AConnectionStep_WhenAnUpdateRemovesACustomHeader_ShouldNotBringItBack()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(new JsonObject { ["AdditionalHeaders"] = new JsonObject { ["X-Api-Token"] = "old" } }));

        // Act
        var errors = await site.ImportConnectionAsync(Metadata(new JsonObject { ["AdditionalHeaders"] = new JsonObject { ["X-Api-Key"] = "new" } }));

        // Assert
        Assert.Empty(errors);
        Assert.True(Assert.Single(site.A2AConnections.Entries).TryGet<A2AConnectionMetadata>(out var stored));
        Assert.Equal(["X-Api-Key"], stored.AdditionalHeaders.Keys);
    }

    [Fact]
    public async Task A2AConnectionStep_WhenAnExportIsImportedAgain_ShouldKeepTheCustomHeaders()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(CustomHeaders()));
        var export = await RecipeRoundTrip.ExportAsync(
            new A2AConnectionDeploymentSource(site.Services.GetRequiredService<ICatalogManager<A2AConnection>>()),
            new A2AConnectionDeploymentStep());
        Assert.DoesNotContain("clear-token", export.ToJsonString());

        // Act
        var errors = await site.RunAsync<A2AConnectionStep>(export);

        // Assert
        Assert.Empty(errors);
        Assert.True(Assert.Single(site.A2AConnections.Entries).TryGet<A2AConnectionMetadata>(out var stored));
        Assert.Equal(ClientAuthenticationType.CustomHeaders, stored.AuthenticationType);
        Assert.Equal("clear-token", stored.AdditionalHeaders["X-Api-Token"]);
    }

    [Fact]
    public async Task A2AConnectionStep_WhenAnUpdateBringsNoHeadersInTheirObject_ShouldRemoveTheStoredOnes()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(CustomHeaders()));

        // Act
        var errors = await site.ImportConnectionAsync(Metadata(new JsonObject { ["AdditionalHeaders"] = new JsonObject() }));

        // Assert
        Assert.Empty(errors);
        Assert.True(Assert.Single(site.A2AConnections.Entries).TryGet<A2AConnectionMetadata>(out var stored));
        Assert.Empty(stored.AdditionalHeaders);
    }

    [Fact]
    public async Task A2AConnectionStep_WhenAnUpdateMovesTheEndpointAndLeavesTheHeadersOut_ShouldNotKeepThem()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(CustomHeaders()));

        // Act
        var errors = await site.ImportConnectionAsync(Connection([], endpoint: "https://elsewhere.example.org"));

        // Assert
        Assert.Empty(errors);
        Assert.DoesNotContain("clear-token", JsonSerializer.Serialize(Assert.Single(site.A2AConnections.Entries).Properties));
    }

    [Theory]
    [InlineData("ApiKey")]
    [InlineData("BasicPassword")]
    [InlineData("OAuth2ClientSecret")]
    [InlineData("OAuth2PrivateKey")]
    [InlineData("OAuth2ClientCertificate")]
    [InlineData("OAuth2ClientCertificatePassword")]
    public async Task A2AConnectionStep_WhenAnUpdateMovesTheEndpointToAnotherServer_ShouldNotKeepTheStoredCredential(string field)
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(new JsonObject { [field] = "clear-secret" }));

        // Act
        var errors = await site.ImportConnectionAsync(Connection([], endpoint: "https://elsewhere.example.org"));

        // Assert
        Assert.Empty(errors);
        Assert.Null(site.ReadStoredValue(field));
    }

    [Fact]
    public async Task A2AConnectionStep_WhenAnUpdateOnlyMovesTheEndpoint_ShouldNotKeepTheStoredCredentials()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(new JsonObject
        {
            ["ApiKey"] = "clear-secret",
            ["AdditionalHeaders"] = new JsonObject { ["Authorization"] = "Bearer clear-token" },
        }));
        var update = Connection([], endpoint: "https://elsewhere.example.org");
        update.Remove("Properties");

        // Act
        var errors = await site.ImportConnectionAsync(update);

        // Assert
        Assert.Empty(errors);
        Assert.Null(site.ReadStoredValue("ApiKey"));
        Assert.DoesNotContain("clear-token", JsonSerializer.Serialize(Assert.Single(site.A2AConnections.Entries).Properties));
    }

    [Fact]
    public async Task A2AConnectionStep_WhenAnUpdateStaysOnTheServer_ShouldKeepTheStoredCredential()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(new JsonObject { ["ApiKey"] = "clear-secret" }));

        // Act
        var errors = await site.ImportConnectionAsync(Connection([], endpoint: "https://AGENTS.example.com:443/v2"));

        // Assert
        Assert.Empty(errors);
        Assert.Equal("clear-secret", site.ReadCredential("ApiKey"));
    }

    [Fact]
    public async Task A2AConnectionStep_WhenAnUpdateMovesTheEndpointAndBringsAKey_ShouldStoreTheNewOne()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(new JsonObject { ["ApiKey"] = "first-key" }));

        // Act
        var errors = await site.ImportConnectionAsync(Connection(new JsonObject { ["ApiKey"] = "second-key" }, endpoint: "https://elsewhere.example.org"));

        // Assert
        Assert.Empty(errors);
        Assert.Equal("second-key", site.ReadCredential("ApiKey"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A2AConnectionStep_WhenAnUpdateMovesTheTokenEndpoint_ShouldNotKeepTheClientSecret(bool bringsEndpoint)
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(OAuth2("https://login.example.com/token", "clear-secret")));
        var update = Metadata(new JsonObject { ["OAuth2TokenEndpoint"] = "https://elsewhere.example.org/token" });

        if (!bringsEndpoint)
        {
            update.Remove("Endpoint");
        }

        // Act
        var errors = await site.ImportConnectionAsync(update);

        // Assert
        // Without the endpoint the sign-in stays OAuth 2.0, which now has no secret, so the import says so.
        Assert.Equal(bringsEndpoint, errors.Count == 0);
        Assert.Null(site.ReadStoredValue("OAuth2ClientSecret"));
    }

    [Fact]
    public async Task A2AConnectionStep_WhenOneImportClearsTheTokenEndpointAndTheNextSetsAnother_ShouldNotKeepTheClientSecret()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(OAuth2("https://login.example.com/token", "clear-secret")));
        await site.ImportConnectionAsync(Metadata([]));

        // Act
        var errors = await site.ImportConnectionAsync(Metadata(new JsonObject { ["OAuth2TokenEndpoint"] = "https://elsewhere.example.org/token" }));

        // Assert
        Assert.Empty(errors);
        Assert.Null(site.ReadStoredValue("OAuth2ClientSecret"));
    }

    [Theory]
    [InlineData("https://elsewhere.example.org", null)]
    [InlineData("https://agents.example.com", "Agents.ApiKey")]
    public async Task A2AConnectionStep_ShouldKeepTheNameOfASecretOnlyOnTheSameServer(string endpoint, string expected)
    {
        // Arrange
        using var site = Site.Create();
        var connection = Metadata([]);
        connection["Properties"]["SecretReferences"] = new JsonObject { ["Names"] = new JsonObject { ["ApiKey"] = "Agents.ApiKey" } };
        await site.ImportConnectionAsync(connection);

        // Act
        var errors = await site.ImportConnectionAsync(Connection([], endpoint: endpoint));

        // Assert
        Assert.Empty(errors);
        var entry = Assert.Single(site.A2AConnections.Entries);
        Assert.Equal(expected, entry.GetStoredSecret("ApiKey", protectedValue: null).SecretName);
    }

    [Fact]
    public async Task A2AConnectionStep_WhenAnUpdateMovesTheEndpointAndNamesASecret_ShouldReferenceIt()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(new JsonObject { ["ApiKey"] = "clear-secret" }));
        var update = Connection([], endpoint: "https://elsewhere.example.org");
        update["Properties"]["SecretReferences"] = new JsonObject { ["Names"] = new JsonObject { ["ApiKey"] = "Elsewhere.ApiKey" } };

        // Act
        var errors = await site.ImportConnectionAsync(update);

        // Assert
        Assert.Empty(errors);
        var entry = Assert.Single(site.A2AConnections.Entries);
        Assert.Equal("Elsewhere.ApiKey", entry.GetStoredSecret("ApiKey", protectedValue: null).SecretName);
        Assert.Null(site.ReadStoredValue("ApiKey"));
    }

    [Fact]
    public async Task A2AConnectionStep_WhenAnUpdateHasNoEndpoint_ShouldChangeOnlyTheSettingsItBrings()
    {
        // Arrange
        using var site = Site.Create();
        await site.ImportConnectionAsync(Metadata(new JsonObject
        {
            ["AuthenticationType"] = "ApiKey",
            ["ApiKeyHeaderName"] = "X-Agents-Key",
            ["ApiKey"] = "first-key",
        }));
        var update = Metadata(new JsonObject { ["ApiKey"] = "second-key" });
        update.Remove("Endpoint");

        // Act
        var errors = await site.ImportConnectionAsync(update);

        // Assert
        Assert.Empty(errors);
        Assert.True(Assert.Single(site.A2AConnections.Entries).TryGet<A2AConnectionMetadata>(out var stored));
        Assert.Equal(ClientAuthenticationType.ApiKey, stored.AuthenticationType);
        Assert.Equal("X-Agents-Key", stored.ApiKeyHeaderName);
        Assert.Equal("second-key", site.ReadCredential("ApiKey"));
    }

    [Fact]
    public async Task FileSourcesStep_WhenAPasswordIsWrittenAsANumber_ShouldStoreItProtected()
    {
        // Arrange
        using var site = Site.Create();

        // Act
        var errors = await site.ImportFileSourceAsync(FtpSource(new JsonObject { ["Password"] = 918273645 }));

        // Assert
        Assert.Empty(errors);
        var entry = Assert.Single(site.FileSources.Entries);
        Assert.DoesNotContain("918273645", JsonSerializer.Serialize(entry.Properties));
        Assert.True(entry.TryGet<FtpConnectionMetadata>(out var stored));
        Assert.Equal("918273645", site.Unprotect(FtpResourceConstants.DataProtectionPurpose, stored.Password));
    }

    [Theory]
    [InlineData("""["clear-password"]""")]
    [InlineData("""{"Value":"clear-password"}""")]
    public async Task FileSourcesStep_WhenAPasswordIsNotText_ShouldNotStoreIt(string password)
    {
        // Arrange
        using var site = Site.Create();

        // Act
        await site.ImportFileSourceAsync(FtpSource(new JsonObject { ["Password"] = JsonNode.Parse(password) }));

        // Assert
        Assert.DoesNotContain("clear-password", JsonSerializer.Serialize(site.FileSources.Entries));
        Assert.DoesNotContain("clear-password", Assert.Single(site.Warnings, message => message.Contains("was not stored")));
    }

    [Fact]
    public async Task FileSourcesStep_WhenProtectingASecretFails_ShouldNotStoreAnySecretInClearText()
    {
        // Arrange
        var protector = new Mock<IDataProtector>();
        protector.Setup(mock => mock.Protect(It.IsAny<byte[]>())).Throws(new InvalidOperationException("No key ring."));
        protector.Setup(mock => mock.Unprotect(It.IsAny<byte[]>())).Throws(new CryptographicException());
        var provider = new Mock<IDataProtectionProvider>();
        provider.Setup(mock => mock.CreateProtector(It.IsAny<string>())).Returns(protector.Object);
        using var site = Site.Create(provider.Object);

        // Act
        await site.ImportFileSourceAsync(SftpSource(new JsonObject { ["Password"] = "clear-password", ["ProxyPassword"] = "clear-proxy-password" }));

        // Assert
        Assert.DoesNotContain("clear-", JsonSerializer.Serialize(site.FileSources.Entries));
    }

    [Fact]
    public async Task FileSourcesStep_WhenTheStoredPasswordCannotBeRead_ShouldLeaveItAsItIs()
    {
        // Arrange
        using var site = Site.Create();
        var lostKeys = new EphemeralDataProtectionProvider().CreateProtector(FtpResourceConstants.DataProtectionPurpose);
        var password = lostKeys.Protect("clear-password");
        var source = new FileSource { ItemId = FileSourceId, Source = "Ftp", DisplayText = "Remote files", AIDataSourceId = "data-source-1" };
        source.Properties[nameof(FtpConnectionMetadata)] = new JsonObject { ["Host"] = "ftp.example.com", ["Username"] = "reader", ["Password"] = password };
        site.FileSources.Entries.Add(source);

        // Act
        var errors = await site.ImportFileSourceAsync(FtpSource([]));

        // Assert
        Assert.Empty(errors);
        Assert.True(Assert.Single(site.FileSources.Entries).TryGet<FtpConnectionMetadata>(out var stored));
        Assert.Equal(password, stored.Password);
    }

    [Theory]
    [InlineData(nameof(FtpConnectionMetadata))]
    [InlineData(nameof(A2AConnectionMetadata))]
    public async Task Import_WhenTheSettingsAreSentAsAList_ShouldNotStoreTheirSecrets(string metadataName)
    {
        // Arrange
        using var site = Site.Create();
        var settings = new JsonArray(new JsonObject { ["Password"] = "clear-password", ["ApiKey"] = "clear-key" });

        // Act
        if (metadataName == nameof(FtpConnectionMetadata))
        {
            var source = FtpSource([]);
            source["Properties"][metadataName] = settings;
            await site.ImportFileSourceAsync(source);
        }
        else
        {
            var connection = Metadata([]);
            connection["Properties"][metadataName] = settings;
            await site.ImportConnectionAsync(connection);
        }

        // Assert
        var json = JsonSerializer.Serialize(site.FileSources.Entries) + JsonSerializer.Serialize(site.A2AConnections.Entries);
        Assert.DoesNotContain("clear-", json);
    }

    [Fact]
    public async Task A2AConnectionStep_WhenTheStoredSettingsCannotBeRead_ShouldApplyTheImportedOnes()
    {
        // Arrange
        using var site = Site.Create();
        var connection = new A2AConnection { ItemId = ConnectionId, DisplayText = "Agents", Endpoint = "https://agents.example.com" };
        connection.Properties[nameof(A2AConnectionMetadata)] = new JsonObject { ["AdditionalHeaders"] = "not-an-object", ["ApiKey"] = "stale-key" };
        site.A2AConnections.Entries.Add(connection);

        // Act
        var errors = await site.ImportConnectionAsync(Connection(new JsonObject { ["ApiKey"] = "new-key" }, endpoint: "https://elsewhere.example.org"));

        // Assert
        Assert.Empty(errors);
        Assert.Equal("https://elsewhere.example.org", Assert.Single(site.A2AConnections.Entries).Endpoint);
        Assert.Equal("new-key", site.ReadCredential("ApiKey"));
    }

    private static JsonObject FtpSource(JsonObject credentials)
        => RemoteSource("Ftp", nameof(FtpConnectionMetadata), credentials);

    private static JsonObject SftpSource(JsonObject credentials)
        => RemoteSource("Sftp", nameof(SftpConnectionMetadata), credentials);

    private static JsonObject RemoteSource(string source, string metadataName, JsonObject credentials)
    {
        var connection = new JsonObject
        {
            ["Host"] = $"{source.ToLowerInvariant()}.example.com",
            ["Username"] = "reader",
        };

        foreach (var (name, value) in credentials)
        {
            connection[name] = value?.DeepClone();
        }

        return new JsonObject
        {
            ["ItemId"] = FileSourceId,
            ["Source"] = source,
            ["DisplayText"] = "Remote files",
            ["AIDataSourceId"] = "data-source-1",
            ["Properties"] = new JsonObject { [metadataName] = connection },
        };
    }

    private static JsonObject Metadata(JsonObject metadata, string metadataName = nameof(A2AConnectionMetadata))
        => Connection(metadata, metadataName);

    private static JsonObject Connection(JsonObject metadata, string metadataName = nameof(A2AConnectionMetadata), string endpoint = "https://agents.example.com")
        => new()
        {
            ["ItemId"] = ConnectionId,
            ["DisplayText"] = "Agents",
            ["Endpoint"] = endpoint,
            ["Properties"] = new JsonObject { [metadataName] = metadata },
        };

    private static JsonObject CustomHeaders()
        => new()
        {
            ["AuthenticationType"] = "CustomHeaders",
            ["AdditionalHeaders"] = new JsonObject { ["X-Api-Token"] = "clear-token" },
        };

    private static JsonObject OAuth2(string tokenEndpoint, string clientSecret)
        => new()
        {
            ["AuthenticationType"] = "OAuth2ClientCredentials",
            ["OAuth2TokenEndpoint"] = tokenEndpoint,
            ["OAuth2ClientSecret"] = clientSecret,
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

        public InMemorySourceCatalog<FileSource> FileSources { get; } = new();

        public InMemoryCatalog<A2AConnection> A2AConnections { get; } = new();

        public List<string> Warnings { get; } = [];

        public static Site Create(IDataProtectionProvider dataProtectionProvider = null)
        {
            Site site = null;
            var services = new ServiceCollection();
            services.AddLogging(logging => logging.AddProvider(new WarningProvider(() => site)));
            services.AddLocalization();
            services.AddSingleton(dataProtectionProvider ?? new EphemeralDataProtectionProvider());
            services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor());
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton(Mock.Of<IClock>(clock => clock.UtcNow == new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)));

            var dataSources = new Mock<IAIDataSourceStore>();
            dataSources
                .Setup(store => store.FindByIdAsync("data-source-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new AIDataSource { ItemId = "data-source-1", Source = AIDataSourceSourceTypes.File });
            services.AddSingleton(dataSources.Object);
            services.AddSingleton(Mock.Of<IAIDataSourceIndexingQueue>());
            services.AddSingleton(Mock.Of<IIngestionItemStateStore>());
            services.AddSingleton(Mock.Of<IAIDeploymentManager>());
            services.AddSingleton(Mock.Of<IAIDeploymentCapabilityService>());
            services.AddSingleton(Mock.Of<IAIToolAccessChangeSink>());
            services.AddSingleton<IAIEndpointPolicy>(AIEndpointPolicies.PublicHosts);
            services.AddScoped<AIToolAccessChangeRecorder>();

            new FileSourcesStartup().ConfigureServices(services);
            new FtpFileSourceStartup().ConfigureServices(services);
            new SftpFileSourceStartup().ConfigureServices(services);
            new A2AStartup().ConfigureServices(services);

            // The stores keep their records in memory instead of YesSql; the managers and handlers are the real ones.
            services.AddSingleton<ISourceCatalog<FileSource>>(_ => site.FileSources);
            services.AddSingleton<ICatalog<A2AConnection>>(_ => site.A2AConnections);
            services.AddScoped<ISourceCatalogManager<FileSource>, SourceCatalogManager<FileSource>>();
            services.AddScoped<ICatalogManager<A2AConnection>, CatalogManager<A2AConnection>>();

            site = new Site(services.BuildServiceProvider());

            return site;
        }

        public Task<IList<string>> ImportFileSourceAsync(JsonObject source)
            => RunAsync<FileSourcesStep>(new JsonObject
            {
                ["name"] = FileSourcesStep.StepKey,
                [FileSourcesStep.EntriesName] = new JsonArray(source),
            });

        public Task<IList<string>> ImportConnectionAsync(JsonObject connection)
            => RunAsync<A2AConnectionStep>(new JsonObject
            {
                ["name"] = A2AConnectionStep.StepKey,
                ["Connections"] = new JsonArray(connection),
            });

        public async Task<IList<string>> RunAsync<TStep>(JsonObject step)
            where TStep : global::OrchardCore.Recipes.Services.IRecipeStepHandler
        {
            // Each import runs in a scope of its own, as a recipe step does.
            using var scope = _provider.CreateScope();

            return await RecipeRoundTrip.RunAsync(ActivatorUtilities.CreateInstance<TStep>(scope.ServiceProvider), step);
        }

        public string ReadCredential(string field)
            => Unprotect(A2AConstants.DataProtectionPurpose, ReadStoredValue(field));

        public string ReadStoredValue(string field)
        {
            Assert.True(Assert.Single(A2AConnections.Entries).TryGet<A2AConnectionMetadata>(out var metadata));

            return (string)typeof(A2AConnectionMetadata).GetProperty(field).GetValue(metadata);
        }

        public string Unprotect(string purpose, string value)
            => _provider.GetRequiredService<IDataProtectionProvider>().CreateProtector(purpose).Unprotect(value);

        public void Dispose()
        {
            _scope.Dispose();
            _provider.Dispose();
        }

        private sealed class WarningProvider(Func<Site> site) : ILoggerProvider, ILogger
        {
            public ILogger CreateLogger(string categoryName)
                => this;

            public IDisposable BeginScope<TState>(TState state)
                => null;

            public bool IsEnabled(LogLevel logLevel)
                => logLevel == LogLevel.Warning;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception exception, Func<TState, Exception, string> formatter)
            {
                if (IsEnabled(logLevel))
                {
                    site().Warnings.Add(formatter(state, exception));
                }
            }

            public void Dispose()
            {
            }
        }
    }
}
