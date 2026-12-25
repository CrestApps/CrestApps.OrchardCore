using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.OpenAI.Core;
using CrestApps.OrchardCore.OpenAI.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.OpenAI.Drivers;

internal sealed class OpenAIProviderConnectionDisplayDriver : DisplayDriver<AIProviderConnection>
{
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<OpenAIProviderConnectionDisplayDriver>("Connection");

    private readonly IServiceProvider _serviceProvider;
    private readonly IAIEndpointPolicy _endpointPolicy;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenAIProviderConnectionDisplayDriver"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="endpointPolicy">The policy for the endpoints AI features call.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OpenAIProviderConnectionDisplayDriver(
        IServiceProvider serviceProvider,
        IAIEndpointPolicy endpointPolicy,
        IStringLocalizer<OpenAIProviderConnectionDisplayDriver> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        _endpointPolicy = endpointPolicy;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIProviderConnection connection, BuildEditorContext context)
    {
        if (!string.Equals(connection.ClientName, OpenAIConstants.ClientName, StringComparison.Ordinal))
        {
            return null;
        }

        return Initialize<OpenAIConnectionViewModel>("OpenAIConnection_Edit", model =>
        {
            var metadata = connection.GetOrCreate<OpenAIConnectionMetadata>();

            model.Endpoint = metadata.Endpoint?.ToString();

            var apiKey = connection.GetStoredSecret(nameof(metadata.ApiKey), metadata.ApiKey);
            model.ApiKey = apiKey.ToInput();
            model.HasApiKey = apiKey.IsSet;
        }).Location(l => l.Zone("Content", "5").Card(_connectionSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProviderConnection connection, UpdateEditorContext context)
    {
        if (!string.Equals(connection.ClientName, OpenAIConstants.ClientName, StringComparison.Ordinal))
        {
            return null;
        }

        var model = new OpenAIConnectionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var metadata = connection.GetOrCreate<OpenAIConnectionMetadata>();
        var currentAddress = metadata.Endpoint?.ToString();

        if (string.IsNullOrEmpty(model.Endpoint))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["Endpoint is a required field"]);
        }
        else if (!Uri.TryCreate(model.Endpoint, UriKind.Absolute, out var endpoint))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["Endpoint must be a valid address."]);
        }
        else if (!_endpointPolicy.IsAllowed(model.Endpoint))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["This address is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections."]);
        }
        else
        {
            metadata.Endpoint = endpoint;
        }

        // The editor never shows the stored key, so whoever changes the address may not know it. Moving the connection to
        // another server must not hand the key to that server. A first address counts too: nobody knows which server a
        // key stored without one, as by a recipe, was entered for.
        var moved = CredentialDestination.IsAnotherServer(currentAddress, metadata.Endpoint?.ToString());
        var apiKey = connection.GetStoredSecret(nameof(metadata.ApiKey), metadata.ApiKey);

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

        metadata.ApiKey = apiKey.ProtectedValue;
        connection.SetSecretName(nameof(metadata.ApiKey), apiKey.SecretName);

        connection.Put(metadata);

        return Edit(connection, context);
    }
}
