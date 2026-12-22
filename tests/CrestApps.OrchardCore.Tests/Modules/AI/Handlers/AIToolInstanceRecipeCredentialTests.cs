using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tooling.Instances;
using CrestApps.Core.AI.Tooling.Instances.Documentation;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.Tools.Handlers;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Handlers;

/// <summary>
/// A recipe that updates a tool instance keeps the stored credentials only while the instance stays on the server they were
/// entered for. The handlers run through the real catalog manager, with CrestApps.Core's handler merging the recipe first.
/// </summary>
public sealed class AIToolInstanceRecipeCredentialTests
{
    private const string InstanceId = "4qkc7h2m9x1r5t8v3w6y0z2b4d";
    private const string Server = "https://api.example.com/v1";
    private const string OtherServer = "https://other.example.net/v1";

    private readonly EphemeralDataProtectionProvider _protection = new();

    [Theory]
    [InlineData(OtherServer, null)]
    [InlineData(OtherServer, "")]
    [InlineData("http://api.example.com/v1", null)]
    public async Task MovingAnHttpTool_WithoutItsCredentials_RemovesTheStoredOnes_AndReportsIt(string baseUrl, string exported)
    {
        // Act
        var (settings, warnings) = await ImportHttpAsync(CreateHttp(), new() { ["BaseUrl"] = baseUrl }, exported);

        // Assert
        Assert.Equal(baseUrl, settings.BaseUrl);
        Assert.False(ProtectedSettingExtensions.HasSecret(settings.ApiKey));
        Assert.False(ProtectedSettingExtensions.HasSecret(settings.BearerToken));
        Assert.False(ProtectedSettingExtensions.HasSecret(settings.Password));
        Assert.False(ProtectedSettingExtensions.HasSecret(settings.ClientSecret));
        Assert.Contains("'orders'", Assert.Single(warnings), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task ChangingOnlyThePath_KeepsTheStoredCredentials(string exported)
    {
        // Act
        var (settings, warnings) = await ImportHttpAsync(CreateHttp(), new() { ["BaseUrl"] = "https://api.example.com/v2" }, exported);

        // Assert
        Assert.Equal("https://api.example.com/v2", settings.BaseUrl);
        Assert.Equal("stored-key", Read(settings.ApiKey));
        Assert.Equal("stored-token", Read(settings.BearerToken));
        Assert.Equal("stored-password", Read(settings.Password));
        Assert.Equal("stored-secret", Read(settings.ClientSecret));
        Assert.Empty(warnings);
    }

    [Fact]
    public async Task ImportingTheExportOfAnUnchangedTool_KeepsItsCredentialsAndHeaders()
    {
        // Arrange
        var stored = CreateHttp();
        stored.Alter<HttpApiRequestToolSettings>(settings => settings.DefaultHeaders = new() { ["Authorization"] = "Bearer stored", ["Accept"] = "text/plain" });
        var export = new JsonObject { ["Properties"] = JsonSerializer.SerializeToNode(stored.Properties) };
        new HttpApiRequestToolInstanceExportHandler().Exporting(new ExportingAIToolInstanceContext(stored, export));

        // Act
        var (instance, warnings) = await ImportAsync(stored, export);

        // Assert
        var settings = instance.GetOrCreate<HttpApiRequestToolSettings>();
        Assert.Equal("stored-key", Read(settings.ApiKey));
        Assert.Equal("stored-secret", Read(settings.ClientSecret));
        Assert.Equal("Bearer stored", settings.DefaultHeaders["Authorization"]);
        Assert.Equal("text/plain", settings.DefaultHeaders["Accept"]);
        Assert.Empty(warnings);
    }

    [Fact]
    public async Task MovingAnHttpTool_KeepsOnlyTheHeadersTheRecipeGives()
    {
        // Arrange
        var stored = CreateHttp();
        stored.Alter<HttpApiRequestToolSettings>(settings => settings.DefaultHeaders = new() { ["Authorization"] = "Bearer stored", ["X-Token"] = "stored", ["Accept"] = "text/plain" });

        // Act: one header is left out, one is blank as in an export, and one is given again.
        var (settings, warnings) = await ImportHttpAsync(stored, new()
        {
            ["BaseUrl"] = OtherServer,
            ["DefaultHeaders"] = new JsonObject { ["X-Token"] = "", ["Accept"] = "text/plain" },
        });

        // Assert
        Assert.Equal("text/plain", Assert.Single(settings.DefaultHeaders).Value);
        Assert.Single(warnings);
    }

    [Fact]
    public async Task MovingAnHttpTool_WithItsKey_SavesTheNewKeyProtected_AndDropsTheTokensOfTheOldServer()
    {
        // Arrange
        var stored = CreateHttp(settings => (settings.BearerToken, settings.Password, settings.ClientSecret) = (null, null, null));
        stored.Put(new HttpApiRequestTokenState { AccessToken = "issued", BaseUrl = Server });

        // Act
        var (instance, warnings) = await ImportAsync(stored, HttpRecipe(new() { ["BaseUrl"] = OtherServer, ["ApiKey"] = "new-key" }));

        // Assert
        Assert.Equal("new-key", Read(instance.GetOrCreate<HttpApiRequestToolSettings>().ApiKey));
        Assert.False(instance.Properties.ContainsKey(nameof(HttpApiRequestTokenState)));
        Assert.Empty(warnings);
    }

    [Theory]
    [InlineData(HttpApiRequestAuthenticationType.OAuth2, "https://login.example.com/token", "https://login.example.com/v2/token", true)]
    [InlineData(HttpApiRequestAuthenticationType.OAuth2, "https://login.example.com/token", "https://evil.example.net/token", false)]
    [InlineData(HttpApiRequestAuthenticationType.Basic, null, "https://evil.example.net/token", false)]
    public async Task ATokenEndpoint_GetsOnlyTheCredentialsEnteredForIt(HttpApiRequestAuthenticationType current, string currentEndpoint, string endpoint, bool kept)
    {
        // Arrange
        var stored = CreateHttp(settings => (settings.AuthenticationType, settings.TokenEndpoint) = (current, currentEndpoint));

        // Act
        var (settings, _) = await ImportHttpAsync(stored, new() { ["AuthenticationType"] = (int)HttpApiRequestAuthenticationType.OAuth2, ["TokenEndpoint"] = endpoint });

        // Assert
        Assert.Equal(kept ? "stored-password" : null, Read(settings.Password));
        Assert.Equal(kept ? "stored-secret" : null, Read(settings.ClientSecret));
    }

    [Fact]
    public async Task ClearingACredential_RemovesIt()
    {
        // Act
        var (settings, warnings) = await ImportHttpAsync(CreateHttp(), new() { ["ApiKey"] = null });

        // Assert
        Assert.Null(Read(settings.ApiKey));
        Assert.Equal("stored-password", Read(settings.Password));
        Assert.Empty(warnings);
    }

    [Theory]
    [InlineData("APP1", "", "stored-key")]
    [InlineData("APP2", "", null)]
    [InlineData("APP2", null, null)]
    [InlineData("APP2", "new-key", "new-key")]
    public async Task TheAlgoliaKey_StaysWithItsApplication(string applicationId, string apiKey, string expected)
    {
        // Arrange
        var stored = new AIToolInstance { ItemId = InstanceId, Name = "docs", Source = DocumentationToolConstants.AlgoliaSourceName };
        stored.Put(new AlgoliaDocumentationToolSettings
        {
            ApplicationId = "APP1",
            IndexName = "docs",
            ApiKey = _protection.CreateProtector(DocumentationToolConstants.AlgoliaDataProtectionPurpose).Protect("stored-key"),
        });
        var settings = new JsonObject { ["ApplicationId"] = applicationId };

        if (apiKey is not null)
        {
            settings["ApiKey"] = apiKey;
        }

        // Act
        var (instance, warnings) = await ImportAsync(stored, new() { ["Properties"] = new JsonObject { [nameof(AlgoliaDocumentationToolSettings)] = settings } });

        // Assert
        var saved = instance.GetOrCreate<AlgoliaDocumentationToolSettings>().ApiKey;
        Assert.Equal(expected, ProtectedSettingExtensions.HasSecret(saved) ? _protection.CreateProtector(DocumentationToolConstants.AlgoliaDataProtectionPurpose).Unprotect(saved) : null);
        Assert.Equal(expected is null ? 1 : 0, warnings.Count);
    }

    [Fact]
    public async Task ANewTool_SavesTheKeyOfTheRecipeProtected()
    {
        // Arrange
        var (manager, _) = CreateManager(new AIToolInstance());

        // Act
        var instance = await manager.NewAsync(HttpApiRequestToolConstants.SourceName, HttpRecipe(new() { ["BaseUrl"] = Server, ["ApiKey"] = "new-key" }), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("new-key", Read(instance.GetOrCreate<HttpApiRequestToolSettings>().ApiKey));
    }

    [Fact]
    public void TheCredentialHandler_RunsAfterTheRecipeIsMerged()
    {
        // Arrange: in the order the features start.
        var services = new ServiceCollection();
        services.AddAICoreServices();
        new ToolInstancesStartup().ConfigureServices(services);

        // Act
        var handlers = services
            .Where(service => service.ServiceType == typeof(ICatalogEntryHandler<AIToolInstance>))
            .Select(service => service.ImplementationType?.Name)
            .ToList();

        // Assert
        var merge = handlers.IndexOf("AIToolInstanceCatalogHandler");

        Assert.True(merge >= 0);
        Assert.True(handlers.IndexOf(nameof(AIToolInstanceCredentialHandler)) > merge);
    }

    private AIToolInstance CreateHttp(Action<HttpApiRequestToolSettings> configure = null)
    {
        var settings = new HttpApiRequestToolSettings
        {
            BaseUrl = Server,
            AuthenticationType = HttpApiRequestAuthenticationType.ApiKey,
            ApiKey = Protect("stored-key"),
            BearerToken = Protect("stored-token"),
            Password = Protect("stored-password"),
            ClientSecret = Protect("stored-secret"),
        };
        configure?.Invoke(settings);

        var instance = new AIToolInstance { ItemId = InstanceId, Name = "orders", Description = "Orders.", Source = HttpApiRequestToolConstants.SourceName };
        instance.Put(settings);

        return instance;
    }

    private static JsonObject HttpRecipe(JsonObject settings)
        => new() { ["Properties"] = new JsonObject { [nameof(HttpApiRequestToolSettings)] = settings } };

    private async Task<(HttpApiRequestToolSettings Settings, List<string> Warnings)> ImportHttpAsync(AIToolInstance stored, JsonObject settings, string exported = null)
    {
        // Null leaves the credentials out.
        if (exported is not null)
        {
            foreach (var name in new[] { "ApiKey", "BearerToken", "Password", "ClientSecret" })
            {
                settings[name] = exported;
            }
        }

        var (instance, warnings) = await ImportAsync(stored, HttpRecipe(settings));

        return (instance.GetOrCreate<HttpApiRequestToolSettings>(), warnings);
    }

    private async Task<(AIToolInstance Instance, List<string> Warnings)> ImportAsync(AIToolInstance stored, JsonObject data)
    {
        var (manager, logger) = CreateManager(stored);

        var instance = await manager.FindByIdAsync(InstanceId, TestContext.Current.CancellationToken);
        await manager.UpdateAsync(instance, data, TestContext.Current.CancellationToken);

        return (instance, logger.At(LogLevel.Warning).ToList());
    }

    private (SourceCatalogManager<AIToolInstance> Manager, RecordingLogger<AIToolInstanceCredentialHandler> Logger) CreateManager(AIToolInstance stored)
    {
        var catalog = new Mock<ISourceCatalog<AIToolInstance>>();
        catalog
            .Setup(x => x.FindByIdAsync(InstanceId, It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(stored));

        var logger = new RecordingLogger<AIToolInstanceCredentialHandler>();
        var services = new ServiceCollection()
            .AddLogging()
            .AddLocalization()
            .AddOptions()
            .AddHttpContextAccessor()
            .AddSingleton(TimeProvider.System)
            .AddCoreAIToolInstances()
            .BuildServiceProvider();

        return (new SourceCatalogManager<AIToolInstance>(
            catalog.Object,
            [.. services.GetServices<ICatalogEntryHandler<AIToolInstance>>(), new AIToolInstanceCredentialHandler(_protection, logger)],
            NullLogger<SourceCatalogManager<AIToolInstance>>.Instance), logger);
    }

    private string Protect(string value)
        => _protection.CreateProtector(HttpApiRequestToolConstants.DataProtectionPurpose).Protect(value);

    private string Read(string value)
        => ProtectedSettingExtensions.HasSecret(value) ? _protection.CreateProtector(HttpApiRequestToolConstants.DataProtectionPurpose).Unprotect(value) : null;
}
