using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI.Azure;
using CrestApps.Core.Azure.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.OpenAI.Azure.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.OpenAI.Azure.Drivers;

internal sealed class AzureOpenAIConnectionDisplayDriver : DisplayDriver<AIProviderConnection>
{
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<AzureOpenAIConnectionDisplayDriver>("Connection");
    private static readonly LocalizationSource _authenticationSource = LocalizationSource.Create<AzureOpenAIConnectionDisplayDriver>("Authentication");

    private readonly IServiceProvider _serviceProvider;
    private readonly IAIEndpointPolicy _endpointPolicy;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AzureOpenAIConnectionDisplayDriver"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="endpointPolicy">The policy for the endpoints AI features call.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AzureOpenAIConnectionDisplayDriver(
        IServiceProvider serviceProvider,
        IAIEndpointPolicy endpointPolicy,
        IStringLocalizer<AzureOpenAIConnectionDisplayDriver> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        _endpointPolicy = endpointPolicy;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIProviderConnection connection, BuildEditorContext context)
    {
        if (!string.Equals(connection.ClientName, AzureOpenAIConstants.ClientName, StringComparison.Ordinal))
        {
            return null;
        }

        return Combine(
            Initialize<AzureOpenAIConnectionViewModel>("AzureOpenAIConnection_Edit", model => Populate(connection, model))
                .Location(l => l.Zone("Content", "5").Card(_connectionSource, "20")),
            Initialize<AzureOpenAIConnectionViewModel>("AzureOpenAIAuthentication_Edit", model => Populate(connection, model))
                .Location(l => l.Zone("Content", "5.1").Card(_authenticationSource, "30")));
    }

    private void Populate(AIProviderConnection connection, AzureOpenAIConnectionViewModel model)
    {
        var metadata = connection.GetOrCreate<AzureConnectionMetadata>();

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
        if (!string.Equals(connection.ClientName, AzureOpenAIConstants.ClientName, StringComparison.Ordinal))
        {
            return null;
        }

        var model = new AzureOpenAIConnectionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var metadata = connection.GetOrCreate<AzureConnectionMetadata>();
        var currentAddress = metadata.Endpoint?.ToString();

        if (model.Endpoint is null || !Uri.TryCreate(model.Endpoint, UriKind.Absolute, out var uri))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["Endpoint is required field."]);
        }
        else if (!_endpointPolicy.IsAllowed(model.Endpoint))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["This address is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections."]);
        }
        else
        {
            metadata.Endpoint = uri;
        }

        metadata.AuthenticationType = model.AuthenticationType;

        var trimmedIdentityId = model.IdentityId?.Trim();
        metadata.IdentityId = string.IsNullOrEmpty(trimmedIdentityId) ? null : trimmedIdentityId;

        // The editor never shows the stored key, so whoever changes the address may not know it. Moving the connection to
        // another server must not hand the key to that server. A first address counts too: nobody knows which server a
        // key stored without one, as by a recipe, was entered for.
        var moved = CredentialDestination.IsAnotherServer(currentAddress, metadata.Endpoint?.ToString());
        var apiKey = connection.GetStoredSecret(nameof(metadata.ApiKey), metadata.ApiKey);

        // The key is only on screen, and only checked, for the authentication type that uses it.
        if (model.AuthenticationType == AzureAuthenticationType.ApiKey)
        {
            apiKey = await CredentialEditor.ApplySecretAsync(
                context,
                _serviceProvider,
                AIConstants.ConnectionProtectorName,
                apiKey,
                model.ApiKey,
                moved,
                Prefix,
                nameof(model.ApiKey),
                S,
                S["API key is required field."]);
        }
        else if (moved)
        {
            // No key is used now, so the one of the previous server is dropped without asking for it.
            apiKey = default;
        }

        metadata.ApiKey = apiKey.ProtectedValue;
        connection.SetSecretName(nameof(metadata.ApiKey), apiKey.SecretName);

        connection.Put(metadata);

        return Edit(connection, context);
    }
}
