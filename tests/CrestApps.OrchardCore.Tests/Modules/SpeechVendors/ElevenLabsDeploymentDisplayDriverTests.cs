using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Services;
using CrestApps.Core.Infrastructure;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.ElevenLabs.Drivers;
using CrestApps.OrchardCore.ElevenLabs.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.Tests.Modules.SpeechVendors;

public sealed class ElevenLabsDeploymentDisplayDriverTests
{
    private readonly EphemeralDataProtectionProvider _dataProtectionProvider = new();

    [Fact]
    public async Task UpdateAsync_NewApiKey_StoresItProtectedSoTheProviderReadsIt()
    {
        // Arrange
        var deployment = new AIDeployment { ClientName = "ElevenLabs" };
        var context = CreateContext(new ElevenLabsDeploymentViewModel { ApiKey = new SecretInputViewModel { Value = "el-secret" } });

        // Act
        await CreateDriver().UpdateAsync(deployment, context);

        // Assert
        Assert.Equal(0, context.Updater.ModelState.ErrorCount);
        Assert.NotEqual("el-secret", deployment.Properties["ApiKey"]);
        var entry = await AIDeploymentConnectionEntryFactory.CreateAsync(deployment, new DataProtectionCredentialReader(_dataProtectionProvider), TestContext.Current.CancellationToken);
        Assert.Equal("el-secret", entry.GetApiKey());
    }

    [Fact]
    public async Task UpdateAsync_BlankApiKeyWithAStoredOne_KeepsTheStoredKey()
    {
        // Arrange
        var stored = _dataProtectionProvider.CreateProtector("AIProviderConnection").Protect("el-secret");
        var deployment = new AIDeployment
        {
            ClientName = "ElevenLabs",
            Properties = new Dictionary<string, object> { ["ApiKey"] = stored },
        };
        var context = CreateContext(new ElevenLabsDeploymentViewModel());

        // Act
        await CreateDriver().UpdateAsync(deployment, context);

        // Assert
        Assert.Equal(0, context.Updater.ModelState.ErrorCount);
        Assert.Equal(stored, deployment.Properties["ApiKey"]);
    }

    [Fact]
    public async Task UpdateAsync_SecretChosen_IsReadByTheProviderAndReplacesTheStoredKey()
    {
        // Arrange
        var secrets = new InMemorySecretManager();
        await secrets.SaveSecretAsync("ElevenLabs.ApiKey", new TextSecret { Text = "from-secret" });
        var services = SecretServices.Create(_dataProtectionProvider, secrets);
        var deployment = new AIDeployment { ClientName = "ElevenLabs", Properties = new Dictionary<string, object> { ["ApiKey"] = "old" } };
        var context = CreateContext(new ElevenLabsDeploymentViewModel { ApiKey = new SecretInputViewModel { Source = SecretInputSource.Secret, SecretName = "ElevenLabs.ApiKey" } });

        // Act
        await new ElevenLabsDeploymentDisplayDriver(services, AIEndpointPolicies.PublicHosts, new PassThroughLocalizer<ElevenLabsDeploymentDisplayDriver>()).UpdateAsync(deployment, context);

        // Assert
        Assert.Equal(0, context.Updater.ModelState.ErrorCount);
        Assert.False(deployment.Properties.ContainsKey("ApiKey"));

        var reader = new SecretCredentialReader(services, _dataProtectionProvider, NullLogger<SecretCredentialReader>.Instance);
        Assert.Equal("from-secret", (await AIDeploymentConnectionEntryFactory.CreateAsync(deployment, reader, TestContext.Current.CancellationToken)).GetApiKey());
    }

    [Fact]
    public async Task UpdateAsync_NoApiKeyAndNoneStored_IsRefused()
    {
        // Arrange
        var deployment = new AIDeployment { ClientName = "ElevenLabs" };
        var context = CreateContext(new ElevenLabsDeploymentViewModel());

        // Act
        await CreateDriver().UpdateAsync(deployment, context);

        // Assert
        Assert.Equal(1, context.Updater.ModelState.ErrorCount);
    }

    [Theory]
    [InlineData("https://api.eu.residency.elevenlabs.io", true)]
    [InlineData("not an address", false)]
    public async Task UpdateAsync_Endpoint_IsStoredOnlyWhenItIsAnAbsoluteAddress(string endpoint, bool stored)
    {
        // Arrange
        var deployment = new AIDeployment { ClientName = "ElevenLabs" };
        var context = CreateContext(new ElevenLabsDeploymentViewModel { ApiKey = new SecretInputViewModel { Value = "el-secret" }, Endpoint = endpoint });

        // Act
        await CreateDriver().UpdateAsync(deployment, context);

        // Assert
        Assert.Equal(stored, deployment.Properties.ContainsKey("Endpoint"));
        Assert.Equal(stored ? 0 : 1, context.Updater.ModelState.ErrorCount);
    }

    [Fact]
    public async Task UpdateAsync_BlankEndpoint_RemovesTheStoredOne()
    {
        // Arrange
        var deployment = new AIDeployment
        {
            ClientName = "ElevenLabs",
            Properties = new Dictionary<string, object> { ["Endpoint"] = "https://api.elevenlabs.io" },
        };
        var context = CreateContext(new ElevenLabsDeploymentViewModel { ApiKey = new SecretInputViewModel { Value = "el-secret" } });

        // Act
        await CreateDriver().UpdateAsync(deployment, context);

        // Assert
        Assert.False(deployment.Properties.ContainsKey("Endpoint"));
    }

    [Fact]
    public async Task UpdateAsync_AnotherProvidersDeployment_IsLeftAlone()
    {
        // Arrange
        var deployment = new AIDeployment { ClientName = "OpenAI" };
        var context = CreateContext(new ElevenLabsDeploymentViewModel { ApiKey = new SecretInputViewModel { Value = "el-secret" } });

        // Act
        var result = await CreateDriver().UpdateAsync(deployment, context);

        // Assert
        Assert.Null(result);
        Assert.Empty(deployment.Properties);
    }

    private ElevenLabsDeploymentDisplayDriver CreateDriver()
    {
        return new ElevenLabsDeploymentDisplayDriver(SecretServices.Create(_dataProtectionProvider), new CrestApps.OrchardCore.AI.Core.AIEndpointPolicy(null, Microsoft.Extensions.Options.Options.Create(new CrestApps.OrchardCore.AI.Core.AIEgressOptions { AllowPrivateNetwork = true })), new PassThroughLocalizer<ElevenLabsDeploymentDisplayDriver>());
    }

    private static UpdateEditorContext CreateContext(ElevenLabsDeploymentViewModel posted)
        => new(null, string.Empty, false, string.Empty, null, null, new FakeUpdateModel(posted));

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name]
            => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(System.Globalization.CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
