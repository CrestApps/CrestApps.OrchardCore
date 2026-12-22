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

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AzureSpeechDeploymentDisplayDriver"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AzureSpeechDeploymentDisplayDriver(
        IDataProtectionProvider dataProtectionProvider,
        IStringLocalizer<AzureSpeechDeploymentDisplayDriver> stringLocalizer)
    {
        _dataProtectionProvider = dataProtectionProvider;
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

        var currentAddress = GetPropertyString(deployment, "Endpoint");

        if (model.Endpoint is null || !Uri.TryCreate(model.Endpoint, UriKind.Absolute, out _))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["A valid endpoint URL is required."]);
        }
        else
        {
            deployment.Properties["Endpoint"] = model.Endpoint;
        }

        deployment.Properties["AuthenticationType"] = model.AuthenticationType.ToString();

        var trimmedIdentityId = model.IdentityId?.Trim();
        deployment.Properties["IdentityId"] = string.IsNullOrEmpty(trimmedIdentityId) ? null : trimmedIdentityId;

        // The editor never shows the stored key, so whoever changes the address may not know it. Moving the deployment to
        // another server must not hand the key to that server. A deployment that signs in another way sends no key, so the
        // key of the previous server is dropped without asking for it.
        var moved = !CredentialDestination.IsSameServer(currentAddress, GetPropertyString(deployment, "Endpoint"));
        var usesApiKey = model.AuthenticationType == AzureAuthenticationType.ApiKey;

        var apiKey = CredentialEditor.ApplySecret(
            context,
            _dataProtectionProvider,
            AIConstants.ConnectionProtectorName,
            moved && !usesApiKey ? null : GetPropertyString(deployment, "ApiKey"),
            model.ApiKey,
            moved,
            Prefix,
            nameof(model.ApiKey),
            S,
            usesApiKey ? S["API key is required."] : null);

        if (ProtectedSettingExtensions.HasSecret(apiKey))
        {
            deployment.Properties["ApiKey"] = apiKey;
        }
        else
        {
            deployment.Properties.Remove("ApiKey");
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
