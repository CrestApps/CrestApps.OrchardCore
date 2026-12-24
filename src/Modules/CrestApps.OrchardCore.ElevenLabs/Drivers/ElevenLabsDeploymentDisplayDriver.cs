using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.ElevenLabs;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.ElevenLabs.ViewModels;
using Microsoft.AspNetCore.DataProtection;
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

    private const string ApiKeyProperty = "ApiKey";
    private const string EndpointProperty = "Endpoint";

    private readonly IDataProtectionProvider _dataProtectionProvider;

    private readonly IAIEndpointPolicy _endpointPolicy;

    internal readonly IStringLocalizer S;

    public ElevenLabsDeploymentDisplayDriver(
        IDataProtectionProvider dataProtectionProvider,
        IAIEndpointPolicy endpointPolicy,
        IStringLocalizer<ElevenLabsDeploymentDisplayDriver> stringLocalizer)
    {
        _dataProtectionProvider = dataProtectionProvider;
        S = stringLocalizer;
        _endpointPolicy = endpointPolicy;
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
            model.HasApiKey = !string.IsNullOrEmpty(GetProperty(deployment, ApiKeyProperty));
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

        // The stored key was given for one endpoint, the provider's own when it is blank; pointing the deployment
        // elsewhere drops it, so it must be entered again.
        if (!SecretDestination.SameOrigin(GetProperty(deployment, EndpointProperty), model.Endpoint))
        {
            deployment.Properties.Remove(ApiKeyProperty);
        }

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

        var hasNewKey = !string.IsNullOrWhiteSpace(model.ApiKey);

        if (!hasNewKey && string.IsNullOrEmpty(GetProperty(deployment, ApiKeyProperty)))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ApiKey), S["API key is required."]);
        }

        if (hasNewKey)
        {
            deployment.Properties[ApiKeyProperty] = _dataProtectionProvider.ProtectSetting(AIConstants.ConnectionProtectorName, model.ApiKey.Trim());
        }

        return Edit(deployment, context);
    }

    private static string GetProperty(AIDeployment deployment, string key)
        => deployment.Properties != null && deployment.Properties.TryGetValue(key, out var value)
            ? value?.ToString()
            : null;
}
