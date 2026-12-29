using System.Text.Json.Nodes;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Recipes;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Handlers;

/// <summary>
/// A recipe that updates an AI deployment that carries its own connection settings keeps the stored key only while the
/// deployment stays on the server the key was entered for. The handlers run through the real catalog manager, in the order
/// they are registered.
/// </summary>
public sealed class AIDeploymentRecipeKeyTests
{
    private const string DeploymentId = "4qkc7h2m9x1r5t8v3w6y0z2b4d";
    private const string StoredKey = "stored-key";
    private const string CurrentAddress = "https://eastus.example.com/speech";
    private const string OtherServer = "https://other.example.net/speech";

    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly string _protectedStoredKey;

    public AIDeploymentRecipeKeyTests()
    {
        _protectedStoredKey = Protector.Protect(StoredKey);
    }

    private IDataProtector Protector
        => _protection.CreateProtector(AIConstants.ConnectionProtectorName);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task MovingTheDeployment_WithoutAKey_RemovesTheStoredKey_AndReportsIt(string exportedKey)
    {
        // Act
        var result = await ImportAsync(CurrentAddress, InProperties(OtherServer, exportedKey));

        // Assert
        Assert.Null(result.ApiKey);
        Assert.Equal(OtherServer, result.Address);
        Assert.Contains("'speech'", Assert.Single(result.Warnings), StringComparison.Ordinal);
    }

    [Fact]
    public async Task MovingTheDeployment_WithTheStoredKeyOfAnExport_RemovesTheStoredKey()
    {
        // Act: an export carries the stored key as it is saved, which is not entering it again.
        var result = await ImportAsync(CurrentAddress, InProperties(OtherServer, _protectedStoredKey));

        // Assert
        Assert.Null(result.ApiKey);
        Assert.Single(result.Warnings);
    }

    [Fact]
    public async Task MovingTheDeployment_WithTheTopLevelEndpoint_RemovesTheStoredKey()
    {
        // Act
        var result = await ImportAsync(CurrentAddress, new JsonObject { ["Endpoint"] = OtherServer });

        // Assert
        Assert.Null(result.ApiKey);
        Assert.Equal(OtherServer, result.Address);
        Assert.Single(result.Warnings);
    }

    [Fact]
    public async Task MovingTheDeployment_WithTheEndpointInAnotherCase_RemovesTheStoredKey()
    {
        // Act: the provider reads the properties ignoring case.
        var result = await ImportAsync(CurrentAddress, new JsonObject { ["Properties"] = new JsonObject { ["endpoint"] = OtherServer } });

        // Assert
        Assert.Null(result.ApiKey);
        Assert.Single(result.Warnings);
    }

    [Fact]
    public async Task MovingTheDeployment_FromTheProvidersDefaultAddress_RemovesTheStoredKey()
    {
        // Act
        var result = await ImportAsync(currentAddress: null, InProperties(OtherServer, apiKey: null));

        // Assert
        Assert.Null(result.ApiKey);
        Assert.Single(result.Warnings);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task ChangingOnlyThePath_KeepsTheStoredKey(string exportedKey)
    {
        // Act
        var result = await ImportAsync(CurrentAddress, InProperties("https://eastus.example.com/v2", exportedKey));

        // Assert
        Assert.Equal(StoredKey, result.ApiKey);
        Assert.Equal("https://eastus.example.com/v2", result.Address);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public async Task StayingOnTheProvidersDefaultAddress_KeepsTheStoredKey()
    {
        // Act
        var result = await ImportAsync(currentAddress: null, new JsonObject { ["ModelName"] = "sonic-3" });

        // Assert
        Assert.Equal(StoredKey, result.ApiKey);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public async Task MovingTheDeployment_WithItsKey_SavesTheNewKey()
    {
        // Act: the key is given in clear text, and it is saved protected.
        var result = await ImportAsync(CurrentAddress, InProperties(OtherServer, "new-key"));

        // Assert
        Assert.Equal("new-key", result.ApiKey);
        Assert.Empty(result.Warnings);
    }

    /// <summary>
    /// Verifies that a secret the deployment names stays with its server too, unless the recipe names it again.
    /// </summary>
    [Theory]
    [InlineData(OtherServer, false, null, 1)]
    [InlineData(OtherServer, true, "Speech.ApiKey", 0)]
    [InlineData("https://eastus.example.com/v2", false, "Speech.ApiKey", 0)]
    public async Task ANamedSecret_StaysWithItsServer(string address, bool isNamedAgain, string expected, int warnings)
    {
        // Arrange
        var stored = new AIDeployment { ItemId = DeploymentId, Name = "speech", ModelName = "speech", Source = "Cartesia" };
        stored.Properties["Endpoint"] = CurrentAddress;
        stored.SetStoredApiKey(new StoredSecret(null, "Speech.ApiKey"));
        var (manager, logger) = CreateManager(stored);
        var data = InProperties(address, apiKey: null);

        if (isNamedAgain)
        {
            data["Properties"][nameof(SecretReferences)] = JsonNode.Parse("""{ "Names": { "ApiKey": "Speech.ApiKey" } }""");
        }

        // Act
        var deployment = await manager.FindByIdAsync(DeploymentId, TestContext.Current.CancellationToken);
        await manager.UpdateAsync(deployment, data, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, deployment.GetStoredApiKey().SecretName);
        Assert.Equal(warnings, logger.At(LogLevel.Warning).Count());
    }

    [Fact]
    public async Task ANewDeployment_SavesTheKeyOfTheRecipeProtected()
    {
        // Arrange
        var (manager, _) = CreateManager(new AIDeployment());

        // Act
        var deployment = await manager.NewAsync("Cartesia", InProperties(CurrentAddress, "new-key"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("new-key", Protector.Unprotect(Read(deployment, "ApiKey")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARecipeThatAddsADeployment_WithTheProtectedKeyOfAnotherOne_SavesNoKey(bool isInProperties)
    {
        // Arrange: whoever has an old export could otherwise have the key sent to a server of their own.
        var entry = isInProperties
            ? InProperties(OtherServer, _protectedStoredKey)
            : new JsonObject { ["Endpoint"] = OtherServer, ["ApiKey"] = _protectedStoredKey };

        // Act
        var (deployment, warnings) = await RunStepAsync(stored: null, entry);

        // Assert
        Assert.Equal(OtherServer, Read(deployment, "Endpoint"));
        Assert.Null(Read(deployment, "ApiKey"));
        Assert.Contains("'speech'", Assert.Single(warnings), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(CurrentAddress, StoredKey)]
    [InlineData(OtherServer, null)]
    public async Task ARecipeWithAnotherProtectedKey_KeepsTheStoredOneOnlyOnItsServer(string address, string expected)
    {
        // Arrange
        var stored = new AIDeployment { ItemId = DeploymentId, Name = "speech", ModelName = "speech", Source = "Cartesia" };
        stored.Properties["Endpoint"] = CurrentAddress;
        stored.Properties["ApiKey"] = _protectedStoredKey;

        // Act
        var (deployment, _) = await RunStepAsync(stored, InProperties(address, Protector.Protect("key-of-another-deployment")));

        // Assert
        var apiKey = Read(deployment, "ApiKey");
        Assert.Equal(expected, string.IsNullOrEmpty(apiKey) ? null : Protector.Unprotect(apiKey));
    }

    [Fact]
    public async Task ADeploymentAMigrationMoves_KeepsItsProtectedKey()
    {
        // Arrange: a migration gives the manager the stored deployment itself, also to replace one it finds.
        var stored = new AIDeployment { ItemId = DeploymentId, Name = "speech", ModelName = "speech", Source = "Cartesia" };
        var (manager, _) = CreateManager(stored);

        // Act
        var created = await manager.NewAsync("Cartesia", InProperties(CurrentAddress, _protectedStoredKey), TestContext.Current.CancellationToken);
        await manager.UpdateAsync(stored, InProperties(CurrentAddress, _protectedStoredKey), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(StoredKey, Protector.Unprotect(Read(created, "ApiKey")));
        Assert.Equal(StoredKey, Protector.Unprotect(Read(stored, "ApiKey")));
    }

    [Fact]
    public void TheKeyHandler_RunsAfterTheRecipeIsMerged()
    {
        // Act
        var handlers = new ServiceCollection()
            .AddAIDeploymentServices()
            .Where(service => service.ServiceType == typeof(ICatalogEntryHandler<AIDeployment>))
            .Select(service => service.ImplementationType)
            .ToList();

        // Assert
        Assert.True(handlers.IndexOf(typeof(AIDeploymentApiKeyHandler)) > handlers.IndexOf(typeof(AIDeploymentHandler)));
        Assert.Contains(typeof(AIDeploymentHandler), handlers);
    }

    private static JsonObject InProperties(string endpoint, string apiKey)
    {
        var properties = new JsonObject { ["Endpoint"] = endpoint };

        // Null leaves the key out.
        if (apiKey is not null)
        {
            properties["ApiKey"] = apiKey;
        }

        return new JsonObject { ["Properties"] = properties };
    }

    private async Task<(AIDeployment Deployment, List<string> Warnings)> RunStepAsync(AIDeployment stored, JsonObject entry)
    {
        var handlers = new List<ICatalogEntryHandler<AIDeployment>>();
        var (inner, _) = CreateManager(stored, handlers);
        var deployment = stored;
        var manager = new Mock<IAIDeploymentManager>();
        manager.Setup(x => x.FindByIdAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns((string id, CancellationToken token) => inner.FindByIdAsync(id, token));
        manager
            .Setup(x => x.NewAsync(It.IsAny<string>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>()))
            .Returns(async (string source, JsonNode data, CancellationToken token) => deployment = await inner.NewAsync(source, data, token));
        manager.Setup(x => x.UpdateAsync(It.IsAny<AIDeployment>(), It.IsAny<JsonNode>(), It.IsAny<CancellationToken>())).Returns((AIDeployment item, JsonNode data, CancellationToken token) => inner.UpdateAsync(item, data, token));
        manager.Setup(x => x.ValidateAsync(It.IsAny<AIDeployment>(), It.IsAny<CancellationToken>())).ReturnsAsync(new ValidationResultDetails());

        var options = new AIOptions();
        options.AddDeploymentProvider("Cartesia", _ => { });
        var logger = new RecordingLogger<AIDeploymentStep>();
        entry["ItemId"] = DeploymentId;
        entry["Name"] = "speech";
        entry["ClientName"] = "Cartesia";

        await new AIDeploymentStep(manager.Object, handlers, Options.Create(options), logger, AIEndpointPolicies.PublicHosts, new PassThroughStringLocalizer<AIDeploymentStep>()).ExecuteAsync(new RecipeExecutionContext
        {
            Name = AIDeploymentStep.StepKey,
            Step = new JsonObject { ["name"] = AIDeploymentStep.StepKey, ["Deployments"] = new JsonArray(entry) },
        });

        return (deployment, logger.At(LogLevel.Warning).ToList());
    }

    private async Task<ImportResult> ImportAsync(string currentAddress, JsonObject data)
    {
        var stored = new AIDeployment { ItemId = DeploymentId, Name = "speech", ModelName = "speech", Source = "Cartesia" };
        stored.Properties["ApiKey"] = _protectedStoredKey;

        if (currentAddress is not null)
        {
            stored.Properties["Endpoint"] = currentAddress;
        }

        var (manager, logger) = CreateManager(stored);

        var deployment = await manager.FindByIdAsync(DeploymentId, TestContext.Current.CancellationToken);
        await manager.UpdateAsync(deployment, data, TestContext.Current.CancellationToken);

        var apiKey = Read(deployment, "ApiKey");

        return new ImportResult(
            Read(deployment, "Endpoint"),
            string.IsNullOrEmpty(apiKey) ? null : Protector.Unprotect(apiKey),
            logger.At(LogLevel.Warning).ToList());
    }

    private (NamedSourceCatalogManager<AIDeployment> Manager, RecordingLogger<AIDeploymentApiKeyHandler> Logger) CreateManager(AIDeployment stored, List<ICatalogEntryHandler<AIDeployment>> handlers = null)
    {
        var catalog = new Mock<INamedSourceCatalog<AIDeployment>>();
        catalog
            .Setup(x => x.FindByIdAsync(DeploymentId, It.IsAny<CancellationToken>()))
            .Returns(() => ValueTask.FromResult(stored));

        var logger = new RecordingLogger<AIDeploymentApiKeyHandler>();
        var mergeHandler = new AIDeploymentHandler(
            new HttpContextAccessor(),
            Mock.Of<IAIProviderConnectionStore>(),
            Options.Create(new AIOptions()),
            Mock.Of<IClock>(),
            new PassThroughStringLocalizer<AIDeploymentHandler>());

        // The step applies an update to a copy through the handlers of its manager, which remember the stored key.
        handlers ??= [];
        handlers.AddRange([mergeHandler, new AIDeploymentApiKeyHandler(_protection, Options.Create(new AIDeploymentAddressOptions()), logger)]);

        var manager = new NamedSourceCatalogManager<AIDeployment>(
            catalog.Object,
            handlers,
            NullLogger<NamedSourceCatalogManager<AIDeployment>>.Instance);

        return (manager, logger);
    }

    private static string Read(AIDeployment deployment, string name)
        => deployment.Properties.TryGetValue(name, out var value) ? value?.ToString() : null;

    private sealed record ImportResult(string Address, string ApiKey, List<string> Warnings);
}
