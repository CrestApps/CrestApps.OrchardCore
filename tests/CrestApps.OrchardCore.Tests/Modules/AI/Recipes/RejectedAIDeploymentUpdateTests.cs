using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Connections;
using CrestApps.Core.AI.Deployments;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Recipes;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Recipes.Models;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Recipes;

/// <summary>
/// The <c>AIDeployment</c> recipe step run through the real deployment manager: a deployment of a provider that holds its
/// own connection settings needs no connection, and an update that is not valid leaves the stored deployment as it was.
/// </summary>
public sealed class RejectedAIDeploymentUpdateTests
{
    private const string DeploymentId = "4qkc7h2m9x1r5t8v3w6y0z2b4d";
    private const string ContainedProvider = "ElevenLabs";
    private const string ConnectedProvider = "OpenAI";

    private readonly Mock<IAIDeploymentStore> _store = new();

    [Theory]
    [InlineData(null)]
    [InlineData("left-over")]
    public async Task ADeploymentOfAProviderWithAContainedConnection_IsImported(string connectionName)
    {
        // Arrange
        var entry = new JsonObject { ["Name"] = "voices", ["ClientName"] = ContainedProvider, ["ModelName"] = "eleven_v3" };

        if (connectionName is not null)
        {
            entry["ConnectionName"] = connectionName;
        }

        // Act
        var errors = await ImportAsync(stored: null, entry);

        // Assert
        Assert.Empty(errors);
        _store.Verify(x => x.CreateAsync(It.Is<AIDeployment>(deployment => deployment.Name == "voices" && deployment.ClientName == ContainedProvider), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("missing")]
    public async Task ADeploymentOfAnotherProvider_StillNeedsAConnection(string connectionName)
    {
        // Arrange
        var entry = new JsonObject { ["Name"] = "chat", ["ClientName"] = ConnectedProvider };

        if (connectionName is not null)
        {
            entry["ConnectionName"] = connectionName;
        }

        // Act
        var errors = await ImportAsync(stored: null, entry);

        // Assert
        Assert.Single(errors);
        _store.Verify(x => x.CreateAsync(It.IsAny<AIDeployment>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnUpdateThatIsNotValid_LeavesTheStoredDeploymentAsItWas()
    {
        // Arrange
        var stored = CreateStored();
        var before = JsonSerializer.Serialize(stored);

        // Act
        var errors = await ImportAsync(stored, new JsonObject
        {
            ["ItemId"] = DeploymentId,
            ["ClientName"] = ConnectedProvider,
            ["ModelName"] = "changed",
            ["ConnectionName"] = "missing",
            ["Properties"] = new JsonObject { ["Endpoint"] = "https://other.example.net/" },
        });

        // Assert
        Assert.Single(errors);
        Assert.Equal(before, JsonSerializer.Serialize(stored));
        _store.Verify(x => x.UpdateAsync(It.IsAny<AIDeployment>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task AnUpdateWithAValueThatCannotBeRead_LeavesTheStoredDeploymentAsItWas()
    {
        // Arrange
        var stored = CreateStored();
        var before = JsonSerializer.Serialize(stored);

        // Act
        var errors = await ImportAsync(stored, new JsonObject
        {
            ["ItemId"] = DeploymentId,
            ["ClientName"] = ConnectedProvider,
            ["ModelName"] = "changed",
            ["Pricing"] = "free",
        });

        // Assert
        Assert.Single(errors);
        Assert.Equal(before, JsonSerializer.Serialize(stored));
        _store.Verify(x => x.UpdateAsync(It.IsAny<AIDeployment>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData("Name")]
    [InlineData("ClientName")]
    [InlineData("ProviderName")]
    public async Task ADeploymentWhoseNameIsANumber_IsLeftOut_AndTheNextOneIsImported(string name)
    {
        // Arrange
        var unreadable = new JsonObject { ["Name"] = "first", ["ClientName"] = ContainedProvider, [name] = 12345 };
        var good = new JsonObject { ["Name"] = "second", ["ClientName"] = ContainedProvider };

        // Act
        var errors = await ImportAsync(stored: null, unreadable, good);

        // Assert
        Assert.Contains("can't be read", Assert.Single(errors), StringComparison.Ordinal);
        _store.Verify(x => x.CreateAsync(It.IsAny<AIDeployment>(), It.IsAny<CancellationToken>()), Times.Once);
        _store.Verify(x => x.CreateAsync(It.Is<AIDeployment>(deployment => deployment.Name == "second"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AValidUpdate_IsSavedOnTheStoredDeployment()
    {
        // Arrange
        var stored = CreateStored();

        // Act
        var errors = await ImportAsync(stored, new JsonObject
        {
            ["ItemId"] = DeploymentId,
            ["ClientName"] = ConnectedProvider,
            ["ModelName"] = "changed",
        });

        // Assert: a recipe that declares no capability updates a deployment that has none to a text chat one.
        Assert.Empty(errors);
        Assert.Equal("changed", stored.ModelName);
        Assert.True(stored.TryGet<AIDeploymentMetadata>(out var metadata));
        Assert.Equal([AIDeploymentFeatureNames.TextGeneration], metadata.Features);
        _store.Verify(x => x.UpdateAsync(stored, It.IsAny<CancellationToken>()), Times.Once);
    }

    private static AIDeployment CreateStored()
        => new()
        {
            ItemId = DeploymentId,
            Name = "chat",
            ModelName = "original",
            Source = ConnectedProvider,
            ConnectionName = "main",
        };

    private async Task<IList<string>> ImportAsync(AIDeployment stored, params JsonNode[] entries)
    {
        _store.Setup(x => x.FindByIdAsync(DeploymentId, It.IsAny<CancellationToken>())).Returns(() => ValueTask.FromResult(stored));

        var connection = new AIProviderConnection { ItemId = "1", Name = "main", Source = ConnectedProvider };
        var connections = new Mock<IAIProviderConnectionStore>();
        connections
            .Setup(x => x.GetAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string source, CancellationToken _) => ValueTask.FromResult<IReadOnlyCollection<AIProviderConnection>>(source == ConnectedProvider ? [connection] : []));

        var options = new AIOptions();
        options.AddDeploymentProvider(ConnectedProvider, _ => { });
        options.AddDeploymentProvider(ContainedProvider, provider => provider.UseContainedConnection = true);

        ICatalogEntryHandler<AIDeployment>[] handlers =
        [
            new AIDeploymentHandler(new HttpContextAccessor(), connections.Object, Options.Create(options), Mock.Of<IClock>(), new PassThroughStringLocalizer<AIDeploymentHandler>()),
        ];
        var manager = new SiteSettingsAIDeploymentManager(
            _store.Object,
            handlers,
            Mock.Of<ISiteService>(),
            NullLogger<SiteSettingsAIDeploymentManager>.Instance,
            Options.Create(new AIDeploymentSlotOptions()));
        var context = new RecipeExecutionContext
        {
            Name = AIDeploymentStep.StepKey,
            Step = new JsonObject { ["name"] = AIDeploymentStep.StepKey, ["Deployments"] = new JsonArray(entries) },
        };

        await new AIDeploymentStep(manager, handlers, Options.Create(options), NullLogger<AIDeploymentStep>.Instance, AIEndpointPolicies.PublicHosts, new PassThroughStringLocalizer<AIDeploymentStep>()).ExecuteAsync(context);

        return context.Errors;
    }
}
