using CrestApps.Core;
using CrestApps.Core.AI.AzureAIInference;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Azure.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AzureAIInference.Models;
using CrestApps.OrchardCore.AzureAIInference.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AzureAIInference.Drivers;

internal sealed class AzureAIInferenceConnectionDisplayDriver : DisplayDriver<AIProviderConnection>
{
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<AzureAIInferenceConnectionDisplayDriver>("Connection");
    private static readonly LocalizationSource _authenticationSource = LocalizationSource.Create<AzureAIInferenceConnectionDisplayDriver>("Authentication");

    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AzureAIInferenceConnectionDisplayDriver"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AzureAIInferenceConnectionDisplayDriver(
        IServiceProvider serviceProvider,
        IStringLocalizer<AzureAIInferenceConnectionDisplayDriver> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIProviderConnection connection, BuildEditorContext context)
    {
        if (!string.Equals(connection.ClientName, AzureAIInferenceConstants.ClientName, StringComparison.Ordinal))
        {
            return null;
        }

        return Combine(
            Initialize<AzureAIInferenceConnectionViewModel>("AzureAIInferenceConnection_Edit", model => Populate(connection, model))
                .Location(l => l.Zone("Content", "5").Card(_connectionSource, "20")),
            Initialize<AzureAIInferenceConnectionViewModel>("AzureAIInferenceAuthentication_Edit", model => Populate(connection, model))
                .Location(l => l.Zone("Content", "5.1").Card(_authenticationSource, "30")));
    }

    private void Populate(AIProviderConnection connection, AzureAIInferenceConnectionViewModel model)
    {
        var metadata = connection.GetOrCreate<AzureAIInferenceConnectionMetadata>();

        model.Endpoint = metadata.Endpoint?.ToString();
        model.AuthenticationTypes =
        [
            new (S["Default authentication"], nameof(AzureAuthenticationType.Default)),
            new (S["Managed identity"], nameof(AzureAuthenticationType.ManagedIdentity)),
            new (S["API key"], nameof(AzureAuthenticationType.ApiKey)),
        ];

        model.AuthenticationType = metadata.AuthenticationType;

        var apiKey = connection.GetStoredSecret(nameof(metadata.ApiKey), metadata.ApiKey);
        model.ApiKey = apiKey.ToInput();
        model.HasApiKey = apiKey.IsSet;
        model.IdentityId = metadata.IdentityId;
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProviderConnection connection, UpdateEditorContext context)
    {
        if (!string.Equals(connection.ClientName, AzureAIInferenceConstants.ClientName, StringComparison.Ordinal))
        {
            return null;
        }

        var model = new AzureAIInferenceConnectionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var metadata = connection.GetOrCreate<AzureAIInferenceConnectionMetadata>();

        if (model.Endpoint is null || !Uri.TryCreate(model.Endpoint, UriKind.Absolute, out var uri))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["Endpoint is required field."]);
        }
        else
        {
            metadata.Endpoint = uri;
        }

        var apiKey = connection.GetStoredSecret(nameof(metadata.ApiKey), metadata.ApiKey);

        // The key is only on screen, and only checked, for the authentication type that uses it.
        if (model.AuthenticationType == AzureAuthenticationType.ApiKey)
        {
            apiKey = await _serviceProvider.ApplySecretAsync(AIConstants.ConnectionProtectorName, apiKey, model.ApiKey, context.Updater.ModelState, $"{Prefix}.{nameof(model.ApiKey)}");
        }

        if (model.AuthenticationType == AzureAuthenticationType.ApiKey && !apiKey.IsSet)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ApiKey), S["API key is required field."]);
        }

        metadata.ApiKey = apiKey.ProtectedValue;
        connection.SetSecretName(nameof(metadata.ApiKey), apiKey.SecretName);

        metadata.AuthenticationType = model.AuthenticationType;

        var trimmedIdentityId = model.IdentityId?.Trim();
        metadata.IdentityId = string.IsNullOrEmpty(trimmedIdentityId) ? null : trimmedIdentityId;

        connection.Put(metadata);

        return Edit(connection, context);
    }
}
