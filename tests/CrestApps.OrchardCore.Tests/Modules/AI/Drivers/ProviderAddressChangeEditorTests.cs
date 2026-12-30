using CrestApps.Core;
using CrestApps.Core.AI.AzureAIInference;
using CrestApps.Core.AI.Cartesia;
using CrestApps.Core.AI.Claude.Models;
using CrestApps.Core.AI.Copilot.Models;
using CrestApps.Core.AI.ElevenLabs;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI;
using CrestApps.Core.AI.OpenAI.Azure;
using CrestApps.Core.AI.OpenAI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tooling.Instances.Documentation;
using CrestApps.Core.Azure.Models;
using CrestApps.OrchardCore.AI.Chat.Claude;
using CrestApps.OrchardCore.AI.Chat.Claude.Drivers;
using CrestApps.OrchardCore.AI.Chat.Claude.Settings;
using CrestApps.OrchardCore.AI.Chat.Claude.ViewModels;
using CrestApps.OrchardCore.AI.Chat.Copilot;
using CrestApps.OrchardCore.AI.Chat.Copilot.Drivers;
using CrestApps.OrchardCore.AI.Chat.Copilot.Settings;
using CrestApps.OrchardCore.AI.Chat.Copilot.ViewModels;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.AI.Tools.Drivers;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.AzureAIInference.Drivers;
using CrestApps.OrchardCore.AzureAIInference.Models;
using CrestApps.OrchardCore.AzureAIInference.ViewModels;
using CrestApps.OrchardCore.Cartesia.Drivers;
using CrestApps.OrchardCore.Cartesia.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.ElevenLabs.Drivers;
using CrestApps.OrchardCore.ElevenLabs.ViewModels;
using CrestApps.OrchardCore.OpenAI.Azure.Drivers;
using CrestApps.OrchardCore.OpenAI.Azure.ViewModels;
using CrestApps.OrchardCore.OpenAI.Drivers;
using CrestApps.OrchardCore.OpenAI.ViewModels;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.SigningKeys;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Entities;
using OrchardCore.Environment.Options;
using OrchardCore.Secrets;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Modules.AI.Drivers;

/// <summary>
/// The AI provider editors keep a stored key that is left blank only while the address stays on the server the key was
/// entered for. Otherwise a person who may edit a connection, but does not know its key, could send the key to a server
/// of their own by changing the address.
/// </summary>
public sealed class ProviderAddressChangeEditorTests
{
    private const string OpenAI = "OpenAI";
    private const string Azure = "Azure";
    private const string Inference = "Inference";
    private const string Speech = "Speech";
    private const string Cartesia = "Cartesia";
    private const string ElevenLabs = "ElevenLabs";
    private const string Claude = "Claude";
    private const string CopilotAzure = "CopilotAzure";
    private const string CopilotOpenAI = "CopilotOpenAI";

    private const string StoredKey = "stored-key";
    private const string CurrentAddress = "https://ai.example.com/v1";
    private const string OtherServer = "https://other.example.net/v1";
    private const string KeyField = "ApiKey";

    private const string SecretName = "Provider.ApiKey";

    private readonly EphemeralDataProtectionProvider _protection = new();
    private readonly InMemorySecretManager _secrets = new();

    private string _storedSecretName;
    private bool _canViewSecrets;

    private IServiceProvider Services
        => SecretServices.Create(_protection, _secrets, _canViewSecrets);

    [Theory]
    [InlineData(OpenAI, OtherServer)]
    [InlineData(OpenAI, "https://ai.example.com:8443/v1")]
    [InlineData(OpenAI, "http://ai.example.com/v1")]
    [InlineData(Azure, OtherServer)]
    [InlineData(Inference, OtherServer)]
    [InlineData(Speech, OtherServer)]
    [InlineData(Cartesia, OtherServer)]
    [InlineData(ElevenLabs, OtherServer)]
    [InlineData(Claude, OtherServer)]
    [InlineData(CopilotAzure, OtherServer)]
    [InlineData(CopilotOpenAI, OtherServer)]
    public async Task ChangingTheServer_WithoutTheKey_IsRefused_AndDropsTheStoredKey(string provider, string address)
    {
        // Act
        var saved = await SaveAsync(provider, CurrentAddress, address, apiKey: null);

        // Assert: one error under the key, and the form keeps the address that was posted.
        Assert.StartsWith("The address changed to another server", Assert.Single(saved.KeyErrors), StringComparison.Ordinal);
        Assert.Null(saved.ApiKey);
        Assert.Equal(address, saved.Address);
    }

    [Theory]
    [InlineData(OpenAI)]
    [InlineData(Azure)]
    [InlineData(Inference)]
    [InlineData(Speech)]
    [InlineData(Cartesia)]
    [InlineData(ElevenLabs)]
    [InlineData(Claude)]
    [InlineData(CopilotAzure)]
    [InlineData(CopilotOpenAI)]
    public async Task ChangingOnlyThePath_KeepsTheStoredKey(string provider)
    {
        // Act
        var saved = await SaveAsync(provider, CurrentAddress, "https://AI.example.com/v2", apiKey: null);

        // Assert
        Assert.True(saved.IsValid);
        Assert.Equal(StoredKey, saved.ApiKey);
    }

    [Theory]
    [InlineData(OpenAI)]
    [InlineData(Azure)]
    [InlineData(Inference)]
    [InlineData(Speech)]
    [InlineData(Cartesia)]
    [InlineData(ElevenLabs)]
    [InlineData(Claude)]
    [InlineData(CopilotAzure)]
    [InlineData(CopilotOpenAI)]
    public async Task ChangingTheServer_WithANewKey_SavesIt(string provider)
    {
        // Act
        var saved = await SaveAsync(provider, CurrentAddress, OtherServer, apiKey: " new-key ");

        // Assert
        Assert.True(saved.IsValid);
        Assert.Equal("new-key", saved.ApiKey);
        Assert.Equal(OtherServer, saved.Address);
    }

    [Theory]
    [InlineData(Azure)]
    [InlineData(Inference)]
    [InlineData(Speech)]
    [InlineData(Claude)]
    public async Task ChangingTheServer_WithoutUsingAKey_SavesAndForgetsTheOldKey(string provider)
    {
        // Act: a later edit that turns the key back on must not find the key of the previous server.
        var saved = await SaveAsync(provider, CurrentAddress, OtherServer, apiKey: null, usesApiKey: false);

        // Assert
        Assert.True(saved.IsValid);
        Assert.Null(saved.ApiKey);
    }

    [Theory]
    [InlineData(Cartesia, OtherServer, false)]
    [InlineData(ElevenLabs, OtherServer, false)]
    [InlineData(Claude, OtherServer, false)]
    [InlineData(Cartesia, CartesiaConstants.DefaultEndpoint, true)]
    [InlineData(ElevenLabs, ElevenLabsConstants.DefaultEndpoint, true)]
    [InlineData(Claude, "https://api.anthropic.com", true)]
    public async Task AKeyStoredForTheDefaultAddress_BelongsToThatServer(string provider, string address, bool saves)
    {
        // Act: no address is stored, so the key was entered for the provider's own server.
        var saved = await SaveAsync(provider, currentAddress: null, address, apiKey: null);

        // Assert
        Assert.Equal(saves, saved.IsValid);
        Assert.Equal(saves ? StoredKey : null, saved.ApiKey);
    }

    /// <summary>
    /// Verifies that a key kept in an Orchard Core secret stays with its server too: moving the address needs the right to
    /// choose secrets, because whoever owns the new server reads the key.
    /// </summary>
    [Theory]
    [InlineData(OpenAI, false)]
    [InlineData(OpenAI, true)]
    [InlineData(Azure, false)]
    [InlineData(Azure, true)]
    [InlineData(Inference, false)]
    [InlineData(Inference, true)]
    [InlineData(Speech, false)]
    [InlineData(Speech, true)]
    [InlineData(Cartesia, false)]
    [InlineData(Cartesia, true)]
    [InlineData(ElevenLabs, false)]
    [InlineData(ElevenLabs, true)]
    [InlineData(Claude, false)]
    [InlineData(Claude, true)]
    [InlineData(CopilotAzure, false)]
    [InlineData(CopilotAzure, true)]
    [InlineData(CopilotOpenAI, false)]
    [InlineData(CopilotOpenAI, true)]
    public async Task ChangingTheServer_KeepsTheNamedSecret_OnlyForWhoMayViewSecrets(string provider, bool canViewSecrets)
    {
        // Arrange
        await UseStoredSecretAsync(canViewSecrets);

        // Act
        var saved = await SaveAsync(provider, CurrentAddress, OtherServer, apiKey: null);

        // Assert
        Assert.Equal(canViewSecrets, saved.IsValid);
        Assert.Equal(canViewSecrets ? 0 : 1, saved.KeyErrors.Length);
        Assert.Equal(canViewSecrets ? SecretName : null, saved.SecretName);
        Assert.Null(saved.ApiKey);
    }

    [Theory]
    [InlineData(OpenAI)]
    [InlineData(Azure)]
    [InlineData(Inference)]
    [InlineData(Speech)]
    [InlineData(Cartesia)]
    [InlineData(ElevenLabs)]
    [InlineData(Claude)]
    [InlineData(CopilotAzure)]
    [InlineData(CopilotOpenAI)]
    public async Task ChangingOnlyThePath_KeepsTheNamedSecret_ForEveryEditor(string provider)
    {
        // Arrange
        await UseStoredSecretAsync(canViewSecrets: false);

        // Act
        var saved = await SaveAsync(provider, CurrentAddress, "https://AI.example.com/v2", apiKey: null);

        // Assert
        Assert.True(saved.IsValid);
        Assert.Equal(SecretName, saved.SecretName);
    }

    [Theory]
    [InlineData(Azure)]
    [InlineData(Inference)]
    [InlineData(Speech)]
    [InlineData(Claude)]
    public async Task ChangingTheServer_WithoutUsingAKey_ForgetsTheNamedSecret(string provider)
    {
        // Arrange
        await UseStoredSecretAsync(canViewSecrets: true);

        // Act
        var saved = await SaveAsync(provider, CurrentAddress, OtherServer, apiKey: null, usesApiKey: false);

        // Assert
        Assert.True(saved.IsValid);
        Assert.Null(saved.SecretName);
    }

    [Theory]
    [InlineData("OTHERAPP", false)]
    [InlineData("other.example.net/", false)]
    [InlineData(" contoso ", true)]
    public async Task Algolia_ChangingTheApplication_AsksForTheKeyAgain(string applicationId, bool saves)
    {
        // Arrange
        var instance = new AIToolInstance { Source = DocumentationToolConstants.AlgoliaSourceName };
        instance.Put(new AlgoliaDocumentationToolSettings
        {
            ApplicationId = "CONTOSO",
            IndexName = "docs",
            ApiKey = _protection.CreateProtector(DocumentationToolConstants.AlgoliaDataProtectionPurpose).Protect(StoredKey),
        });

        var driver = new AlgoliaDocumentationToolInstanceDisplayDriver(Services, new PassThroughStringLocalizer<AlgoliaDocumentationToolInstanceDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new AlgoliaDocumentationToolInstanceViewModel { ApplicationId = applicationId, IndexName = "docs" });

        // Act
        await driver.UpdateAsync(instance, context);

        // Assert
        var settings = instance.GetOrCreate<AlgoliaDocumentationToolSettings>();
        Assert.Equal(saves, context.Updater.ModelState.IsValid);
        Assert.Equal(saves, !string.IsNullOrEmpty(settings.ApiKey));
        Assert.Equal(applicationId.Trim(), settings.ApplicationId);
    }

    private async Task UseStoredSecretAsync(bool canViewSecrets)
    {
        await _secrets.SaveSecretAsync(SecretName, new TextSecret { Text = "from-secret" });
        _storedSecretName = SecretName;
        _canViewSecrets = canViewSecrets;
    }

    private Task<SavedConnection> SaveAsync(string provider, string currentAddress, string address, string apiKey, bool usesApiKey = true)
    {
        return provider switch
        {
            OpenAI => SaveOpenAIAsync(currentAddress, address, apiKey),
            Azure => SaveAzureAsync(currentAddress, address, apiKey, usesApiKey),
            Inference => SaveInferenceAsync(currentAddress, address, apiKey, usesApiKey),
            Speech => SaveSpeechAsync(currentAddress, address, apiKey, usesApiKey),
            Cartesia => SaveCartesiaAsync(currentAddress, address, apiKey),
            ElevenLabs => SaveElevenLabsAsync(currentAddress, address, apiKey),
            Claude => SaveClaudeAsync(currentAddress, address, apiKey, usesApiKey),
            CopilotAzure => SaveCopilotAsync("azure", currentAddress, address, apiKey),
            CopilotOpenAI => SaveCopilotAsync("openai", currentAddress, address, apiKey),
            _ => throw new ArgumentOutOfRangeException(nameof(provider)),
        };
    }

    private async Task<SavedConnection> SaveOpenAIAsync(string currentAddress, string address, string apiKey)
    {
        var connection = new AIProviderConnection { Source = OpenAIConstants.ClientName };
        connection.Put(new OpenAIConnectionMetadata { Endpoint = new Uri(currentAddress), ApiKey = StoredValue() });
        connection.SetSecretName(KeyField, _storedSecretName);
        var driver = new OpenAIProviderConnectionDisplayDriver(Services, AIEndpointPolicies.PublicHosts, new PassThroughStringLocalizer<OpenAIProviderConnectionDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new OpenAIConnectionViewModel { Endpoint = address, ApiKey = Post(apiKey) });

        await driver.UpdateAsync(connection, context);

        var metadata = connection.GetOrCreate<OpenAIConnectionMetadata>();

        return Read(context, metadata.ApiKey, metadata.Endpoint?.ToString()) with { SecretName = connection.GetStoredSecret(KeyField, null).SecretName };
    }

    private async Task<SavedConnection> SaveAzureAsync(string currentAddress, string address, string apiKey, bool usesApiKey)
    {
        var connection = new AIProviderConnection { Source = AzureOpenAIConstants.ClientName };
        connection.Put(new AzureConnectionMetadata { Endpoint = new Uri(currentAddress), AuthenticationType = AzureAuthenticationType.ApiKey, ApiKey = StoredValue() });
        connection.SetSecretName(KeyField, _storedSecretName);
        var driver = new AzureOpenAIConnectionDisplayDriver(Services, AIEndpointPolicies.PublicHosts, new PassThroughStringLocalizer<AzureOpenAIConnectionDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new AzureOpenAIConnectionViewModel { Endpoint = address, ApiKey = Post(apiKey), AuthenticationType = GetAuthenticationType(usesApiKey) });

        await driver.UpdateAsync(connection, context);

        var metadata = connection.GetOrCreate<AzureConnectionMetadata>();

        return Read(context, metadata.ApiKey, metadata.Endpoint?.ToString()) with { SecretName = connection.GetStoredSecret(KeyField, null).SecretName };
    }

    private async Task<SavedConnection> SaveInferenceAsync(string currentAddress, string address, string apiKey, bool usesApiKey)
    {
        var connection = new AIProviderConnection { Source = AzureAIInferenceConstants.ClientName };
        connection.Put(new AzureAIInferenceConnectionMetadata { Endpoint = new Uri(currentAddress), AuthenticationType = AzureAuthenticationType.ApiKey, ApiKey = StoredValue() });
        connection.SetSecretName(KeyField, _storedSecretName);
        var driver = new AzureAIInferenceConnectionDisplayDriver(Services, AIEndpointPolicies.PublicHosts, new PassThroughStringLocalizer<AzureAIInferenceConnectionDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new AzureAIInferenceConnectionViewModel { Endpoint = address, ApiKey = Post(apiKey), AuthenticationType = GetAuthenticationType(usesApiKey) });

        await driver.UpdateAsync(connection, context);

        var metadata = connection.GetOrCreate<AzureAIInferenceConnectionMetadata>();

        return Read(context, metadata.ApiKey, metadata.Endpoint?.ToString()) with { SecretName = connection.GetStoredSecret(KeyField, null).SecretName };
    }

    private async Task<SavedConnection> SaveSpeechAsync(string currentAddress, string address, string apiKey, bool usesApiKey)
    {
        var deployment = CreateDeployment(AzureOpenAIConstants.AzureSpeechClientName, currentAddress);
        var driver = new AzureSpeechDeploymentDisplayDriver(Services, AIEndpointPolicies.PublicHosts, new PassThroughStringLocalizer<AzureSpeechDeploymentDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new AzureSpeechDeploymentViewModel { Endpoint = address, ApiKey = Post(apiKey), AuthenticationType = GetAuthenticationType(usesApiKey) });

        await driver.UpdateAsync(deployment, context);

        return Read(context, deployment);
    }

    private async Task<SavedConnection> SaveCartesiaAsync(string currentAddress, string address, string apiKey)
    {
        var deployment = CreateDeployment(CartesiaConstants.ClientName, currentAddress);
        var driver = new CartesiaDeploymentDisplayDriver(Services, AIEndpointPolicies.PublicHosts, new PassThroughStringLocalizer<CartesiaDeploymentDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new CartesiaDeploymentViewModel { Endpoint = address, ApiKey = Post(apiKey) });

        await driver.UpdateAsync(deployment, context);

        return Read(context, deployment);
    }

    private async Task<SavedConnection> SaveElevenLabsAsync(string currentAddress, string address, string apiKey)
    {
        var deployment = CreateDeployment(ElevenLabsConstants.ClientName, currentAddress);
        var driver = new ElevenLabsDeploymentDisplayDriver(Services, AIEndpointPolicies.PublicHosts, new PassThroughStringLocalizer<ElevenLabsDeploymentDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new ElevenLabsDeploymentViewModel { Endpoint = address, ApiKey = Post(apiKey) });

        await driver.UpdateAsync(deployment, context);

        return Read(context, deployment);
    }

    private async Task<SavedConnection> SaveClaudeAsync(string currentAddress, string address, string apiKey, bool usesApiKey)
    {
        const string purpose = "CrestApps.OrchardCore.AI.Chat.Claude.Settings";
        var settings = new ClaudeSettings { AuthenticationType = ClaudeAuthenticationType.ApiKey, BaseUrl = currentAddress, ProtectedApiKey = StoredValue(purpose) };

        var site = new SiteSettings();
        site.Put(new ClaudeSecretSettings { ApiKeySecretName = _storedSecretName });

        // The client only lists the models when the editor renders.
        var driver = new ClaudeSettingsDisplayDriver(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("ana") } }, TestSecurity.Granting(ClaudePermissionProvider.ManageClaudeSettings), Services, AIEndpointPolicies.PublicHosts, null, new PassThroughStringLocalizer<ClaudeSettingsDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new ClaudeSettingsViewModel
        {
            AuthenticationType = usesApiKey ? ClaudeAuthenticationType.ApiKey : ClaudeAuthenticationType.NotConfigured,
            BaseUrl = address,
            ApiKey = Post(apiKey),
        });

        await driver.UpdateAsync(site, settings, context);

        return Read(context, settings.ProtectedApiKey, settings.BaseUrl, purpose) with { SecretName = site.GetOrCreate<ClaudeSecretSettings>().ApiKeySecretName };
    }

    private async Task<SavedConnection> SaveCopilotAsync(string providerType, string currentAddress, string address, string apiKey)
    {
        const string purpose = "CrestApps.OrchardCore.AI.Chat.Copilot.Settings";
        var settings = new CopilotSettings { AuthenticationType = CopilotAuthenticationType.ApiKey, BaseUrl = currentAddress, ProtectedApiKey = StoredValue(purpose) };

        var site = new SiteSettings();
        site.Put(new CopilotSecretSettings { ApiKeySecretName = _storedSecretName });

        // The callback address is only computed when the editor renders.
        var driver = new CopilotSettingsDisplayDriver(
            new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = TestSecurity.User("ana") } },
            TestSecurity.Granting(CopilotPermissionProvider.ManageCopilotSettings),
            Services,
            AIEndpointPolicies.PublicHosts,
            null,
            Mock.Of<IOptionsUpdateNotifier>(),
            new PassThroughHtmlLocalizer<CopilotSettingsDisplayDriver>(),
            new PassThroughStringLocalizer<CopilotSettingsDisplayDriver>());
        var context = PostedFormUpdateModel.CreateContext(new CopilotSettingsViewModel
        {
            AuthenticationType = CopilotAuthenticationType.ApiKey,
            ProviderType = providerType,
            BaseUrl = address,
            ApiKey = Post(apiKey),
            DefaultModel = "gpt",
            AzureApiVersion = "2026-01-01",
        });

        await driver.UpdateAsync(site, settings, context);

        return Read(context, settings.ProtectedApiKey, settings.BaseUrl, purpose) with { SecretName = site.GetOrCreate<CopilotSecretSettings>().ApiKeySecretName };
    }

    private AIDeployment CreateDeployment(string clientName, string address)
    {
        var deployment = new AIDeployment { Source = clientName };
        deployment.SetStoredApiKey(new StoredSecret(StoredValue(), _storedSecretName));

        if (address is not null)
        {
            deployment.Properties["Endpoint"] = address;
        }

        return deployment;
    }

    // A record that names a secret keeps no value of its own.
    private string StoredValue(string purpose = AIConstants.ConnectionProtectorName)
        => _storedSecretName is null ? Protect(StoredKey, purpose) : null;

    // The form posts the secret it shows, and no value, when the user doesn't touch the key.
    private SecretInputViewModel Post(string apiKey)
        => _storedSecretName is not null && apiKey is null
            ? new SecretInputViewModel { Source = SecretInputSource.Secret, SecretName = _storedSecretName }
            : new SecretInputViewModel { Value = apiKey };

    private static AzureAuthenticationType GetAuthenticationType(bool usesApiKey)
        => usesApiKey ? AzureAuthenticationType.ApiKey : AzureAuthenticationType.ManagedIdentity;

    private string Protect(string value, string purpose = AIConstants.ConnectionProtectorName)
        => _protection.CreateProtector(purpose).Protect(value);

    private SavedConnection Read(UpdateEditorContext context, AIDeployment deployment)
        => Read(context, deployment.Properties.TryGetValue("ApiKey", out var apiKey) ? apiKey?.ToString() : null, deployment.Properties["Endpoint"]?.ToString()) with { SecretName = deployment.GetStoredApiKey().SecretName };

    private SavedConnection Read(UpdateEditorContext context, string protectedKey, string address, string purpose = AIConstants.ConnectionProtectorName)
    {
        var errors = context.Updater.ModelState.TryGetValue(KeyField, out var entry)
            ? entry.Errors.Select(error => error.ErrorMessage).ToArray()
            : [];

        return new SavedConnection(
            context.Updater.ModelState.IsValid,
            errors,
            string.IsNullOrEmpty(protectedKey) ? null : _protection.CreateProtector(purpose).Unprotect(protectedKey),
            address);
    }

    private sealed record SavedConnection(bool IsValid, string[] KeyErrors, string ApiKey, string Address, string SecretName = null);
}
