using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI.Azure;
using CrestApps.Core.Azure.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.OpenAI.Azure.ViewModels;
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

    private readonly IServiceProvider _serviceProvider;
    private readonly IAIEndpointPolicy _endpointPolicy;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AzureSpeechDeploymentDisplayDriver"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="endpointPolicy">The policy for the endpoints AI features call.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AzureSpeechDeploymentDisplayDriver(
        IServiceProvider serviceProvider,
        IAIEndpointPolicy endpointPolicy,
        IStringLocalizer<AzureSpeechDeploymentDisplayDriver> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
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
        model.ApiKey = deployment.GetStoredApiKey().ToInput();
        model.HasApiKey = deployment.GetStoredApiKey().IsSet;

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

        var currentAddress = GetPropertyString(deployment, "Endpoint");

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

        // The editor never shows the stored key, so whoever changes the address may not know it. Moving the deployment to
        // another server must not hand the key to that server. A first address counts too: nobody knows which server a key
        // stored without one, as by a recipe, was entered for.
        var moved = CredentialDestination.IsAnotherServer(currentAddress, GetPropertyString(deployment, "Endpoint"));

        // The key is on screen only for this type. Its secret may be gone, which must not stop another type from saving.
        if (model.AuthenticationType == AzureAuthenticationType.ApiKey)
        {
            deployment.SetStoredApiKey(await CredentialEditor.ApplySecretAsync(
                context,
                _serviceProvider,
                AIConstants.ConnectionProtectorName,
                deployment.GetStoredApiKey(),
                model.ApiKey,
                moved,
                Prefix,
                nameof(model.ApiKey),
                S,
                S["API key is required."]));
        }
        else if (moved)
        {
            // No key is used now, so the one of the previous server is dropped without asking for it.
            deployment.SetStoredApiKey(default);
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
