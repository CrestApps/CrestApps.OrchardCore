using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI.Azure;
using CrestApps.Core.Azure.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.OpenAI.Azure.ViewModels;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.OpenAI.Azure.Drivers;

internal sealed class AzureSpeechDeploymentDisplayDriver : DisplayDriver<AIDeployment>
{
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<AzureSpeechDeploymentDisplayDriver>("Connection");
    private static readonly LocalizationSource _authenticationSource = LocalizationSource.Create<AzureSpeechDeploymentDisplayDriver>("Authentication");

    private readonly IDataProtectionProvider _dataProtectionProvider;

    private readonly IAIEndpointPolicy _endpointPolicy;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AzureSpeechDeploymentDisplayDriver"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="endpointPolicy">The policy for the endpoints AI features call.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AzureSpeechDeploymentDisplayDriver(
        IDataProtectionProvider dataProtectionProvider,
        IAIEndpointPolicy endpointPolicy,
        IStringLocalizer<AzureSpeechDeploymentDisplayDriver> stringLocalizer)
    {
        _dataProtectionProvider = dataProtectionProvider;
        _endpointPolicy = endpointPolicy;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIDeployment deployment, BuildEditorContext context)
    {
        if (!string.Equals(deployment.ClientName, AzureOpenAIConstants.AzureSpeechClientName, StringComparison.Ordinal))
        {
            return null;
        }

        return Combine(
            Initialize<AzureSpeechDeploymentViewModel>("AzureSpeechDeployment_Edit", model => Populate(deployment, model))
                .Location(l => l.Zone("Content", "5").Card(_connectionSource, "20")),
            Initialize<AzureSpeechDeploymentViewModel>("AzureSpeechDeploymentAuthentication_Edit", model => Populate(deployment, model))
                .Location(l => l.Zone("Content", "5.1").Card(_authenticationSource, "30")));
    }

    private void Populate(AIDeployment deployment, AzureSpeechDeploymentViewModel model)
    {
        model.Endpoint = GetPropertyString(deployment, "Endpoint");

        var authTypeStr = GetPropertyString(deployment, "AuthenticationType");

        if (!string.IsNullOrEmpty(authTypeStr) && Enum.TryParse<AzureAuthenticationType>(authTypeStr, true, out var authType))
        {
            model.AuthenticationType = authType;
        }

        model.IdentityId = GetPropertyString(deployment, "IdentityId");
        model.HasApiKey = !string.IsNullOrEmpty(GetPropertyString(deployment, "ApiKey"));

        model.AuthenticationTypes =
        [
            new (S["Default authentication"], nameof(AzureAuthenticationType.Default)),
            new (S["Managed identity"], nameof(AzureAuthenticationType.ManagedIdentity)),
            new (S["API key"], nameof(AzureAuthenticationType.ApiKey)),
        ];
    }

    public override async Task<IDisplayResult> UpdateAsync(AIDeployment deployment, UpdateEditorContext context)
    {
        if (!string.Equals(deployment.ClientName, AzureOpenAIConstants.AzureSpeechClientName, StringComparison.Ordinal))
        {
            return null;
        }

        var model = new AzureSpeechDeploymentViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        deployment.Properties ??= new Dictionary<string, object>();

        // The stored key was given for one endpoint and one way of signing in; changing either drops it.
        var storedAuthentication = Enum.TryParse<AzureAuthenticationType>(GetPropertyString(deployment, "AuthenticationType"), true, out var parsed) ? parsed : default;

        if (!SecretDestination.SameOrigin(GetPropertyString(deployment, "Endpoint"), model.Endpoint) ||
            storedAuthentication != model.AuthenticationType)
        {
            deployment.Properties.Remove("ApiKey");
        }

        if (model.Endpoint is null || !Uri.TryCreate(model.Endpoint, UriKind.Absolute, out _))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["A valid endpoint URL is required."]);
        }
        else if (!_endpointPolicy.IsAllowed(model.Endpoint))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["This address is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections."]);
        }
        else
        {
            deployment.Properties["Endpoint"] = model.Endpoint;
        }

        deployment.Properties["AuthenticationType"] = model.AuthenticationType.ToString();

        var trimmedIdentityId = model.IdentityId?.Trim();
        deployment.Properties["IdentityId"] = string.IsNullOrEmpty(trimmedIdentityId) ? null : trimmedIdentityId;

        var hasNewKey = !string.IsNullOrWhiteSpace(model.ApiKey);
        var existingKey = GetPropertyString(deployment, "ApiKey");

        if (model.AuthenticationType == AzureAuthenticationType.ApiKey && string.IsNullOrEmpty(existingKey) && !hasNewKey)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ApiKey), S["API key is required."]);
        }

        if (hasNewKey)
        {
            deployment.Properties["ApiKey"] = _dataProtectionProvider.ProtectSetting(AIConstants.ConnectionProtectorName, model.ApiKey.Trim());
        }

        return Edit(deployment, context);
    }

    private static string GetPropertyString(AIDeployment deployment, string key)
    {
        if (deployment.Properties != null && deployment.Properties.TryGetValue(key, out var value))
        {
            return value?.ToString();
        }

        return null;
    }
}
