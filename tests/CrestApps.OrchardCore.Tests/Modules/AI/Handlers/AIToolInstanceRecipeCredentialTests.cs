using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tooling.Instances;
using CrestApps.Core.AI.Tooling.Instances.Documentation;
using CrestApps.Core.AI.Tooling.Parameters;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.Recipes;
using CrestApps.OrchardCore.AI.Tools.Handlers;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Recipes.Models;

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

    /// <summary>
    /// Verifies that the secrets a tool names stay with their server too: a move drops them, except the ones the recipe names
    /// again, and a password for a token endpoint never goes to the API.
    /// </summary>
    [Theory]
    [InlineData("""{ "BaseUrl": "https://other.example.net/v1" }""", null, null, null, 1)]
    [InlineData("""{ "BaseUrl": "https://other.example.net/v1" }""", "Orders.ApiKey", "Orders.ApiKey", null, 1)]
    [InlineData("""{ "BaseUrl": "https://api.example.com/v2" }""", null, "Orders.ApiKey", "Orders.Password", 0)]
    [InlineData("""{ "TokenEndpoint": "https://evil.example.net/token" }""", null, null, null, 1)]
    [InlineData("""{ "AuthenticationType": 2 }""", null, "Orders.ApiKey", null, 1)]
    public async Task TheSecretsAToolNames_StayWithTheirServer(string changes, string namedAgain, string apiKey, string password, int warnings)
    {
        // Arrange
        var stored = CreateHttp(settings =>
        {
            (settings.ApiKey, settings.BearerToken, settings.Password, settings.ClientSecret) = (null, null, null, null);
            (settings.AuthenticationType, settings.TokenEndpoint) = (HttpApiRequestAuthenticationType.OAuth2, "https://login.example.com/token");
        });
        stored.SetSecretName(nameof(HttpApiRequestToolSettings.ApiKey), "Orders.ApiKey");
        stored.SetSecretName(nameof(HttpApiRequestToolSettings.Password), "Orders.Password");
        var recipe = HttpRecipe(JsonNode.Parse(changes).AsObject());

        if (namedAgain is not null)
        {
            recipe["Properties"][nameof(SecretReferences)] = new JsonObject { ["Names"] = new JsonObject { ["ApiKey"] = namedAgain } };
        }

        // Act
        var (instance, reported) = await ImportAsync(stored, recipe);

        // Assert
        Assert.Equal(apiKey, instance.GetStoredSecret(nameof(HttpApiRequestToolSettings.ApiKey), null).SecretName);
        Assert.Equal(password, instance.GetStoredSecret(nameof(HttpApiRequestToolSettings.Password), null).SecretName);
        Assert.Equal(warnings, reported.Count);
    }

    [Theory]
    [InlineData("APP1", "Docs.ApiKey")]
    [InlineData("APP2", null)]
    public async Task TheSecretOfAnAlgoliaTool_StaysWithItsApplication(string applicationId, string expected)
    {
        // Arrange
        var stored = new AIToolInstance { ItemId = InstanceId, Name = "docs", Source = DocumentationToolConstants.AlgoliaSourceName };
        stored.Put(new AlgoliaDocumentationToolSettings { ApplicationId = "APP1", IndexName = "docs" });
        stored.SetSecretName(nameof(AlgoliaDocumentationToolSettings.ApiKey), "Docs.ApiKey");

        // Act
        var (instance, warnings) = await ImportAsync(stored, new() { ["Properties"] = new JsonObject { [nameof(AlgoliaDocumentationToolSettings)] = new JsonObject { ["ApplicationId"] = applicationId } } });

        // Assert
        Assert.Equal(expected, instance.GetStoredSecret(nameof(AlgoliaDocumentationToolSettings.ApiKey), null).SecretName);
        Assert.Equal(expected is null ? 1 : 0, warnings.Count);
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

    // Only "Properties" is merged, so a header under a name in another letter case was never given to the tool.
    [Fact]
    public async Task MovingAnHttpTool_IgnoresAHeaderTheToolDoesNotGet()
    {
        // Arrange
        var stored = CreateHttp(settings => settings.DefaultHeaders = new() { ["Authorization"] = "Bearer stored" });
        var data = new JsonObject
        {
            ["properties"] = new JsonObject { [nameof(HttpApiRequestToolSettings)] = new JsonObject { ["DefaultHeaders"] = new JsonObject { ["Authorization"] = "x" } } },
            ["Properties"] = new JsonObject { [nameof(HttpApiRequestToolSettings)] = new JsonObject { ["BaseUrl"] = OtherServer } },
        };

        // Act
        var (instance, warnings) = await ImportAsync(stored, data);

        // Assert
        var settings = instance.GetOrCreate<HttpApiRequestToolSettings>();
        Assert.Equal(OtherServer, settings.BaseUrl);
        Assert.DoesNotContain("Bearer stored", settings.DefaultHeaders?.Values ?? Enumerable.Empty<string>());
        Assert.Single(warnings);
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

    [Theory]
    [InlineData(HttpApiRequestAuthenticationType.OAuth2, HttpApiRequestAuthenticationType.Basic, false)]
    [InlineData(HttpApiRequestAuthenticationType.OAuth2, HttpApiRequestAuthenticationType.ApiKey, false)]
    [InlineData(HttpApiRequestAuthenticationType.Basic, HttpApiRequestAuthenticationType.ApiKey, true)]
    public async Task APasswordForATokenEndpoint_NeverGoesToTheApi(HttpApiRequestAuthenticationType current, HttpApiRequestAuthenticationType next, bool kept)
    {
        // Arrange
        var stored = CreateHttp(settings => (settings.AuthenticationType, settings.TokenEndpoint) = (current, "https://login.example.com/token"));

        // Act
        var (settings, warnings) = await ImportHttpAsync(stored, new() { ["AuthenticationType"] = (int)next });

        // Assert
        Assert.Equal(kept ? "stored-password" : null, Read(settings.Password));
        Assert.Equal("stored-key", Read(settings.ApiKey));
        Assert.Equal(kept ? 0 : 1, warnings.Count);
    }

    [Theory]
    [InlineData("https://api.example.com/v2", null, "stored-parameter")]
    [InlineData("https://api.example.com/v2", "", "stored-parameter")]
    [InlineData(OtherServer, null, null)]
    [InlineData(OtherServer, "", null)]
    [InlineData(OtherServer, "new-value", "new-value")]
    public async Task ASecretParameter_StaysWithItsServer(string baseUrl, string given, string expected)
    {
        // Arrange
        var stored = CreateHttp(settings => (settings.ApiKey, settings.BearerToken, settings.Password, settings.ClientSecret) = (null, null, null, null));
        stored.Put(SecretParameter(Protect("stored-parameter")));
        var recipe = HttpRecipe(new() { ["BaseUrl"] = baseUrl });

        if (given is not null)
        {
            recipe["Properties"][nameof(AIToolInstanceParametersMetadata)] = JsonSerializer.SerializeToNode(SecretParameter(given));
        }

        // Act
        var (instance, warnings) = await ImportAsync(stored, recipe);

        // Assert
        Assert.Equal(expected, Read(Assert.Single(AIToolParameterBinder.GetParameters(instance)).DefaultValue?.ToString()));
        Assert.Equal(expected is null ? 1 : 0, warnings.Count);
    }

    [Theory]
    [InlineData(OtherServer, null, null)]
    [InlineData(Server, "", "stored-key")]
    public async Task ARecipeThatNamesTheTool_FollowsTheSameRule(string baseUrl, string apiKey, string expected)
    {
        // Arrange: the entry has no ID, so the step finds the instance by its name, in the store.
        var stored = CreateHttp();
        var settings = new JsonObject { ["BaseUrl"] = baseUrl };

        if (apiKey is not null)
        {
            settings["ApiKey"] = apiKey;
        }

        var entry = HttpRecipe(settings);
        entry["Name"] = "orders";

        // Act
        await RunStepAsync(stored, entry);

        // Assert
        var saved = stored.GetOrCreate<HttpApiRequestToolSettings>();
        Assert.Equal(baseUrl, saved.BaseUrl);
        Assert.Equal(expected, Read(saved.ApiKey));
    }

    [Fact]
    public async Task ProtectedText_IsNotTakenAsACredentialEnteredAgain()
    {
        // Arrange: the encrypted value of "key", under another name and as the API key, for another server.
        var stored = CreateHttp(settings => (settings.ApiKey, settings.BearerToken, settings.Password, settings.ClientSecret) = (null, null, null, null));
        var protectedText = Protect("stored-parameter");
        stored.Put(SecretParameter(protectedText));
        var renamed = SecretParameter(protectedText);
        renamed.Parameters[0].Name = "key2";
        var recipe = HttpRecipe(new() { ["BaseUrl"] = OtherServer, ["ApiKey"] = protectedText });
        recipe["Properties"][nameof(AIToolInstanceParametersMetadata)] = JsonSerializer.SerializeToNode(renamed);
        recipe["Source"] = HttpApiRequestToolConstants.SourceName;
        recipe["Name"] = "orders";

        // Act
        var (updated, updateWarnings) = await ImportAsync(stored, (JsonObject)recipe.DeepClone());
        var (manager, logger) = CreateManager(stored: null);
        var created = await manager.NewAsync(HttpApiRequestToolConstants.SourceName, recipe, TestContext.Current.CancellationToken);

        // Assert
        foreach (var instance in new[] { updated, created })
        {
            Assert.Null(instance.GetOrCreate<HttpApiRequestToolSettings>().ApiKey);
            Assert.All(AIToolParameterBinder.GetParameters(instance), parameter => Assert.Null(parameter.DefaultValue));
        }

        Assert.Single(updateWarnings);
        Assert.Single(logger.At(LogLevel.Warning));
    }

    [Fact]
    public async Task ATokenOfAnotherApplication_IsSavedAsItsCredential()
    {
        // Arrange: ASP.NET Core issues its own bearer tokens with Data Protection too, so they look like protected text.
        var token = new EphemeralDataProtectionProvider().CreateProtector("Identity.Bearer").Protect("ticket");

        // Act
        var (settings, warnings) = await ImportHttpAsync(CreateHttp(), new() { ["BaseUrl"] = OtherServer, ["ApiKey"] = "new-key", ["Password"] = "new-password", ["ClientSecret"] = "new-secret", ["BearerToken"] = token });

        // Assert
        Assert.Equal(token, Read(settings.BearerToken));
        Assert.Empty(warnings);
    }

    [Fact]
    public async Task ACopyMadeToCheckAChange_KeepsTheStoredCredentials()
    {
        // Arrange
        var stored = CreateHttp();
        stored.Put(SecretParameter(Protect("stored-parameter")));
        var (manager, logger) = CreateManager(stored);
        await manager.FindByIdAsync(InstanceId, TestContext.Current.CancellationToken);

        // Act
        var copy = await manager.NewAsync(stored.Source, JsonSerializer.SerializeToNode(stored), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("stored-key", Read(copy.GetOrCreate<HttpApiRequestToolSettings>().ApiKey));
        Assert.Equal("stored-parameter", Read(Assert.Single(AIToolParameterBinder.GetParameters(copy)).DefaultValue?.ToString()));
        Assert.Empty(logger.At(LogLevel.Warning));
    }

    [Theory]
    [InlineData(Server, "stored-parameter")]
    [InlineData(OtherServer, null)]
    public async Task AnExport_HoldsNoSecretParameter_AndIsImportedWithoutIt(string baseUrl, string expected)
    {
        // Arrange
        var stored = CreateHttp(settings => (settings.ApiKey, settings.BearerToken, settings.Password, settings.ClientSecret) = (null, null, null, null));
        stored.Description = "Finds orders";
        stored.Put(SecretParameter(Protect("stored-parameter")));
        var export = (JsonObject)JsonSerializer.SerializeToNode(stored);
        new HttpApiRequestToolInstanceExportHandler().Exporting(new ExportingAIToolInstanceContext(stored, export));
        var exported = export.ToJsonString();
        export["Properties"][nameof(HttpApiRequestToolSettings)]["BaseUrl"] = baseUrl;

        // Act
        var errors = await RunStepAsync(stored, export);

        // Assert
        Assert.DoesNotContain("CfDJ8", exported, StringComparison.Ordinal);
        Assert.Empty(errors);
        Assert.Equal(expected, Read(Assert.Single(AIToolParameterBinder.GetParameters(stored)).DefaultValue?.ToString()));
    }

    [Fact]
    public async Task ASecretParameter_IsKept_WhenOnlyTheWayOfSigningInChanges()
    {
        // Arrange
        var stored = CreateHttp(settings => (settings.ApiKey, settings.BearerToken, settings.Password, settings.ClientSecret) = (null, null, null, null));
        stored.Put(SecretParameter(Protect("stored-parameter")));

        // Act
        var (instance, warnings) = await ImportAsync(stored, HttpRecipe(new()
        {
            ["AuthenticationType"] = (int)HttpApiRequestAuthenticationType.OAuth2,
            ["TokenEndpoint"] = "https://login.example.com/token",
        }));

        // Assert
        Assert.Equal("stored-parameter", Read(Assert.Single(AIToolParameterBinder.GetParameters(instance)).DefaultValue?.ToString()));
        Assert.Empty(warnings);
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

    [Theory]
    [InlineData(Server)]
    [InlineData(OtherServer)]
    public async Task ACredentialEnteredInTheEditor_IsSaved(string baseUrl)
    {
        // Arrange: the editor protects what was typed, and saves the instance without JSON.
        var stored = CreateHttp();
        stored.Put(SecretParameter(Protect("stored-parameter")));
        stored.Alter<HttpApiRequestToolSettings>(settings => settings.DefaultHeaders = new() { ["X-Tenant"] = "stored-header" });
        var (manager, logger) = CreateManager(stored);
        var instance = await manager.FindByIdAsync(InstanceId, TestContext.Current.CancellationToken);

        instance.Alter<HttpApiRequestToolSettings>(settings =>
        {
            settings.BaseUrl = baseUrl;
            settings.ApiKey = Protect("new-key");
            settings.BearerToken = Protect("new-token");
            settings.Password = Protect("new-password");
            settings.ClientSecret = Protect("new-secret");
            settings.DefaultHeaders = new() { ["X-Tenant"] = "new-header" };
        });
        instance.Put(SecretParameter(Protect("new-parameter")));

        // Act
        await manager.UpdateAsync(instance, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        var saved = instance.GetOrCreate<HttpApiRequestToolSettings>();
        Assert.Equal(baseUrl, saved.BaseUrl);
        Assert.Equal("new-key", Read(saved.ApiKey));
        Assert.Equal("new-token", Read(saved.BearerToken));
        Assert.Equal("new-password", Read(saved.Password));
        Assert.Equal("new-secret", Read(saved.ClientSecret));
        Assert.Equal("new-header", saved.DefaultHeaders["X-Tenant"]);
        Assert.Equal("new-parameter", Read(Assert.Single(instance.GetOrCreate<AIToolInstanceParametersMetadata>().Parameters).DefaultValue?.ToString()));
        Assert.Empty(logger.At(LogLevel.Warning));
    }

    [Theory]
    [InlineData("app-1")]
    [InlineData("app-2")]
    public async Task AnAlgoliaKeyEnteredInTheEditor_IsSaved(string applicationId)
    {
        // Arrange
        var protector = _protection.CreateProtector(DocumentationToolConstants.AlgoliaDataProtectionPurpose);
        var stored = new AIToolInstance { ItemId = InstanceId, Name = "docs", Source = DocumentationToolConstants.AlgoliaSourceName };
        stored.Put(new AlgoliaDocumentationToolSettings { ApplicationId = "app-1", ApiKey = protector.Protect("stored-key") });
        var (manager, logger) = CreateManager(stored);
        var instance = await manager.FindByIdAsync(InstanceId, TestContext.Current.CancellationToken);

        instance.Alter<AlgoliaDocumentationToolSettings>(settings =>
        {
            settings.ApplicationId = applicationId;
            settings.ApiKey = protector.Protect("new-key");
        });

        // Act
        await manager.UpdateAsync(instance, cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("new-key", protector.Unprotect(instance.GetOrCreate<AlgoliaDocumentationToolSettings>().ApiKey));
        Assert.Empty(logger.At(LogLevel.Warning));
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

    private async Task<IList<string>> RunStepAsync(AIToolInstance stored, JsonObject entry)
    {
        var (manager, _) = CreateManager(stored);
        var names = new Mock<INamedCatalog<AIToolInstance>>();
        names.Setup(x => x.FindByNameAsync(stored.Name, It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult(stored));
        var context = new RecipeExecutionContext
        {
            Name = "AIToolInstances",
            Step = new JsonObject { ["name"] = "AIToolInstances", ["Instances"] = new JsonArray(entry) },
        };

        await new AIToolInstanceStep(manager, names.Object, Options.Create(new AIOptions()), AIEndpointPolicies.PublicHosts, new PassThroughStringLocalizer<AIToolInstanceStep>()).ExecuteAsync(context);

        return context.Errors;
    }

    private static AIToolInstanceParametersMetadata SecretParameter(string value)
        => new() { Parameters = [new() { Name = "key", Fill = AIToolParameterFill.Fixed, IsSecret = true, Binding = "Query", DefaultValue = value }] };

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
            .Configure<AIOptions>(options => options.AddToolInstanceSource(HttpApiRequestToolConstants.SourceName, entry => entry.Parameters = HttpApiRequestParameterBindings.CreateCapabilities()))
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
