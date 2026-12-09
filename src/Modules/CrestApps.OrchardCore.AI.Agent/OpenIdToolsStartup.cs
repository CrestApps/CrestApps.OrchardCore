using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Agent.OpenId;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Registers the tools that list and read OpenID Connect client applications and that list OpenID Connect scopes, when
/// the OpenID Connect Management feature is on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.OpenIdManagement)]
public sealed class OpenIdToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenIdToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OpenIdToolsStartup(IStringLocalizer<OpenIdToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListOpenIdApplicationsTool>(ListOpenIdApplicationsTool.TheName)
            .WithTitle(S["List OpenID Applications"])
            .WithDescription(S["Lists the OpenID Connect client applications registered on this site with id, client id, display name and type; optional search by display name and paging."])
            .WithCategory(S["OpenID Connect"])
            .Selectable();

        services.AddCoreAITool<GetOpenIdApplicationTool>(GetOpenIdApplicationTool.TheName)
            .WithTitle(S["Get OpenID Application"])
            .WithDescription(S["Gets one OpenID application by id or client id: type, consent type, redirect URIs, allowed flows and endpoints, PKCE and PAR requirements, roles and scopes. It never returns the client secret."])
            .WithCategory(S["OpenID Connect"])
            .Selectable();

        services.AddCoreAITool<ListOpenIdScopesTool>(ListOpenIdScopesTool.TheName)
            .WithTitle(S["List OpenID Scopes"])
            .WithDescription(S["Lists the OpenID scopes with name, display name, description and resources."])
            .WithCategory(S["OpenID Connect"])
            .Selectable();

        services.AddCoreAITool<SaveOpenIdApplicationTool>(SaveOpenIdApplicationTool.TheName)
            .WithTitle(S["Save OpenID Application"])
            .WithDescription(S["Creates or changes an OpenID client: type, flows, endpoints, redirect URIs, scopes, roles, PKCE and consent. Lists replace the current ones. The client secret is never set from the chat: an existing client keeps it, and a new confidential client is created on the Applications page."])
            .WithCategory(S["OpenID Connect"])
            .AsSecurity()
            .Selectable();

        services.AddCoreAITool<DeleteOpenIdApplicationTool>(DeleteOpenIdApplicationTool.TheName)
            .WithTitle(S["Delete OpenID Application"])
            .WithDescription(S["Deletes an OpenID client; every app that signs in with it stops working. It cannot be undone."])
            .WithCategory(S["OpenID Connect"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<SaveOpenIdScopeTool>(SaveOpenIdScopeTool.TheName)
            .WithTitle(S["Save OpenID Scope"])
            .WithDescription(S["Creates or changes an OpenID scope: name, display name, description and resources."])
            .WithCategory(S["OpenID Connect"])
            .AsSecurity()
            .Selectable();

        services.AddCoreAITool<DeleteOpenIdScopeTool>(DeleteOpenIdScopeTool.TheName)
            .WithTitle(S["Delete OpenID Scope"])
            .WithDescription(S["Deletes an OpenID scope; clients that ask for it can no longer get it. It cannot be undone."])
            .WithCategory(S["OpenID Connect"])
            .AsDestructive()
            .Selectable();
    }
}

/// <summary>
/// Registers the tools that read and change the OpenID server and validation settings, through Orchard Core's
/// deployment and recipe steps, when OpenID and Deployment are on (issue 1412, O10).
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.OpenId, OrchardCoreFeatureIds.Deployment)]
public sealed class OpenIdServerSettingsToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenIdServerSettingsToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OpenIdServerSettingsToolsStartup(IStringLocalizer<OpenIdServerSettingsToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<GetOpenIdServerSettingsTool>(GetOpenIdServerSettingsTool.TheName)
            .WithTitle(S["Get OpenID Server Settings"])
            .WithDescription(S["Reads the OpenID server settings (endpoints, flows, token formats, certificates, authority) or the validation settings (authority, audience, metadata address, tenant)."])
            .WithCategory(S["OpenID Connect"])
            .Selectable();

        services.AddCoreAITool<SaveOpenIdServerSettingsTool>(SaveOpenIdServerSettingsTool.TheName)
            .WithTitle(S["Save OpenID Server Settings"])
            .WithDescription(S["Changes the OpenID server or validation settings: send only the settings to change, by the names getOpenIdServerSettings returns. A wrong value can stop every app from signing in."])
            .WithCategory(S["OpenID Connect"])
            .AsSecurity()
            .Selectable();
    }
}
