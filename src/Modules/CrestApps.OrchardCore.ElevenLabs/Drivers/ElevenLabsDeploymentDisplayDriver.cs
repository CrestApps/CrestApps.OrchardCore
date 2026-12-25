using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.ElevenLabs;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.ElevenLabs.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.ElevenLabs.Drivers;

/// <summary>
/// Edits the API key and endpoint an ElevenLabs deployment holds, its contained connection.
/// </summary>
internal sealed class ElevenLabsDeploymentDisplayDriver : DisplayDriver<AIDeployment>
{
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<ElevenLabsDeploymentDisplayDriver>("Connection");

    private const string EndpointProperty = "Endpoint";

    private readonly IServiceProvider _serviceProvider;
    private readonly IAIEndpointPolicy _endpointPolicy;

    internal readonly IStringLocalizer S;

    public ElevenLabsDeploymentDisplayDriver(
        IServiceProvider serviceProvider,
        IAIEndpointPolicy endpointPolicy,
        IStringLocalizer<ElevenLabsDeploymentDisplayDriver> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        _endpointPolicy = endpointPolicy;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIDeployment deployment, BuildEditorContext context)
    {
        if (!string.Equals(deployment.ClientName, ElevenLabsConstants.ClientName, StringComparison.Ordinal))
        {
            return null;
        }

        return Initialize<ElevenLabsDeploymentViewModel>("ElevenLabsDeployment_Edit", model =>
        {
            model.Endpoint = GetProperty(deployment, EndpointProperty);
            model.ApiKey = deployment.GetStoredApiKey().ToInput();
            model.HasApiKey = deployment.GetStoredApiKey().IsSet;
        }).Location(l => l.Zone("Content", "5").Card(_connectionSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIDeployment deployment, UpdateEditorContext context)
    {
        if (!string.Equals(deployment.ClientName, ElevenLabsConstants.ClientName, StringComparison.Ordinal))
        {
            return null;
        }

        var model = new ElevenLabsDeploymentViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        deployment.Properties ??= new Dictionary<string, object>();

        var currentAddress = GetAddress(deployment);

        if (string.IsNullOrWhiteSpace(model.Endpoint))
        {
            deployment.Properties.Remove(EndpointProperty);
        }
        else if (!Uri.TryCreate(model.Endpoint, UriKind.Absolute, out _))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["Endpoint must be a valid address."]);
        }
        else if (!_endpointPolicy.IsAllowed(model.Endpoint))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["This address is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections."]);
        }
        else
        {
            deployment.Properties[EndpointProperty] = model.Endpoint;
        }

        // The editor never shows the stored key, so whoever changes the address may not know it. Moving the deployment to
        // another server must not hand the key to that server.
        deployment.SetStoredApiKey(await CredentialEditor.ApplySecretAsync(
            context,
            _serviceProvider,
            AIConstants.ConnectionProtectorName,
            deployment.GetStoredApiKey(),
            model.ApiKey,
            moved: !CredentialDestination.IsSameServer(currentAddress, GetAddress(deployment)),
            Prefix,
            nameof(model.ApiKey),
            S,
            S["API key is required."]));

        return Edit(deployment, context);
    }

    // A deployment without an endpoint of its own sends its key to the provider's default address.
    private static string GetAddress(AIDeployment deployment)
    {
        var endpoint = GetProperty(deployment, EndpointProperty);

        return string.IsNullOrWhiteSpace(endpoint) ? ElevenLabsConstants.DefaultEndpoint : endpoint;
    }

    private static string GetProperty(AIDeployment deployment, string key)
        => deployment.Properties != null && deployment.Properties.TryGetValue(key, out var value)
            ? value?.ToString()
            : null;
}
