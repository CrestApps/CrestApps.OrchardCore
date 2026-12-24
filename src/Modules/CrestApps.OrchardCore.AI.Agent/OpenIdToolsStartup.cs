using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.OpenId;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;
using OrchardCore.OpenId;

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
            .WithTitle(S["List OpenID applications"])
            .WithDescription(S["Lists the OpenID Connect client applications registered on this site with ID, client ID, display name and type; optional search by display name and paging."])
            .WithCategory(S["OpenID Connect"])
            .AsRead()
            .RequirePermission(OpenIdPermissions.ManageApplications)
            .Selectable();

        services.AddCoreAITool<GetOpenIdApplicationTool>(GetOpenIdApplicationTool.TheName)
            .WithTitle(S["Get OpenID application"])
            .WithDescription(S["Gets one OpenID application by ID or client ID: type, consent type, redirect URIs, allowed flows and endpoints, PKCE and PAR requirements, roles and scopes. It never returns the client secret."])
            .WithCategory(S["OpenID Connect"])
            .AsRead()
            .RequirePermission(OpenIdPermissions.ManageApplications)
            .Selectable();

        services.AddCoreAITool<ListOpenIdScopesTool>(ListOpenIdScopesTool.TheName)
            .WithTitle(S["List OpenID scopes"])
            .WithDescription(S["Lists the OpenID scopes with name, display name, description and resources."])
            .WithCategory(S["OpenID Connect"])
            .AsRead()
            .RequirePermission(OpenIdPermissions.ManageScopes)
            .Selectable();
    }
}
