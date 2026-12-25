using System.Text.Json.Nodes;
using CrestApps.Core.AI.Cartesia;
using CrestApps.Core.AI.ElevenLabs;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI.Azure;
using CrestApps.Core.Azure.Models;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.OpenAI.Azure.Drivers;
using CrestApps.OrchardCore.OpenAI.Azure.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Handlers;

/// <summary>
/// A speech deployment that names no address and one that names its provider's default address are on the same server, so
/// typing the default address, or removing it, keeps the stored key.
/// </summary>
public sealed class AIDeploymentDefaultAddressTests
{
    private const string OtherServer = "https://other.example.net";

    private readonly EphemeralDataProtectionProvider _protection = new();

    /// <summary>
    /// Verifies that the stored key is kept or dropped by the server the deployment really uses, with the default address
    /// the provider's module registers.
    /// </summary>
    [Theory]
    [InlineData(CartesiaConstants.ClientName, null, CartesiaConstants.DefaultEndpoint, true)]
    [InlineData(CartesiaConstants.ClientName, CartesiaConstants.DefaultEndpoint + "/", null, true)]
    [InlineData(CartesiaConstants.ClientName, null, OtherServer, false)]
    [InlineData(CartesiaConstants.ClientName, OtherServer, null, false)]
    [InlineData(ElevenLabsConstants.ClientName, null, ElevenLabsConstants.DefaultEndpoint, true)]
    [InlineData(ElevenLabsConstants.ClientName, ElevenLabsConstants.DefaultEndpoint + "/", null, true)]
    [InlineData(ElevenLabsConstants.ClientName, null, OtherServer, false)]
    [InlineData(ElevenLabsConstants.ClientName, OtherServer, null, false)]
    [InlineData(ElevenLabsConstants.ClientName, null, CartesiaConstants.DefaultEndpoint, false)]
    public async Task TheStoredKey_StaysWithTheServerTheDeploymentUses(string clientName, string before, string after, bool keeps)
    {
        // Arrange
        var services = new ServiceCollection();
        new CrestApps.OrchardCore.Cartesia.Startup().ConfigureServices(services);
        new CrestApps.OrchardCore.ElevenLabs.Startup().ConfigureServices(services);
        await using var provider = services.BuildServiceProvider();

        var logger = new RecordingLogger<AIDeploymentApiKeyHandler>();
        var handler = new AIDeploymentApiKeyHandler(_protection, provider.GetRequiredService<IOptions<AIDeploymentAddressOptions>>(), logger);
        var stored = _protection.CreateProtector(AIConstants.ConnectionProtectorName).Protect("stored-key");
        var deployment = new AIDeployment { ItemId = "d1", Name = "speech", ModelName = "speech", Source = clientName };
        deployment.Properties["ApiKey"] = stored;
        SetEndpoint(deployment, before);

        // Act
        await handler.LoadedAsync(new LoadedContext<AIDeployment>(deployment), TestContext.Current.CancellationToken);
        SetEndpoint(deployment, after);
        await handler.UpdatingAsync(new UpdatingContext<AIDeployment>(deployment, new JsonObject()), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(keeps, deployment.GetStoredApiKey().IsSet);
        Assert.Equal(keeps ? 0 : 1, logger.At(LogLevel.Warning).Count());
    }

    /// <summary>
    /// Verifies that the Azure Speech editor asks for the key when a deployment stored without an address gets its first
    /// one, instead of saving it without its key, and that a first save with a key, or without a stored one to lose, works.
    /// </summary>
    [Theory]
    [InlineData(true, null, false)]
    [InlineData(true, "entered", true)]
    [InlineData(false, "entered", true)]
    public async Task TheAzureSpeechEditor_AsksForTheKeyWithTheFirstAddress(bool hasStoredKey, string posted, bool saves)
    {
        // Arrange
        var deployment = new AIDeployment { ItemId = "d1", Name = "speech", ModelName = "speech", ClientName = AzureOpenAIConstants.AzureSpeechClientName };

        if (hasStoredKey)
        {
            deployment.SetStoredApiKey(new StoredSecret("stored", null));
        }

        var driver = new AzureSpeechDeploymentDisplayDriver(SecretServices.Create(_protection), AIEndpointPolicies.PublicHosts, new PassThroughStringLocalizer<AzureSpeechDeploymentDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new AzureSpeechDeploymentViewModel
        {
            Endpoint = OtherServer,
            AuthenticationType = AzureAuthenticationType.ApiKey,
            ApiKey = new SecretInputViewModel { Value = posted },
        });

        // Act
        await driver.UpdateAsync(deployment, context);

        // Assert
        Assert.Equal(saves, context.Updater.ModelState.IsValid);
        Assert.Equal(!saves, context.Updater.ModelState.TryGetValue(nameof(AzureSpeechDeploymentViewModel.ApiKey), out var entry) && entry.Errors.Count > 0);
    }

    private static void SetEndpoint(AIDeployment deployment, string endpoint)
    {
        if (endpoint is null)
        {
            deployment.Properties.Remove("Endpoint");
        }
        else
        {
            deployment.Properties["Endpoint"] = endpoint;
        }
    }
}
