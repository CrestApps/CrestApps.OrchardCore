using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Geo.AI.Access;

/// <summary>
/// Checks the permission to manage service territories, as the finder of the Territories page does. A street address is
/// looked up with the maps provider the site pays for, so it also needs the permission for the settings of that provider.
/// </summary>
internal sealed class FindServiceTerritoryPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="FindServiceTerritoryPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public FindServiceTerritoryPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => GeoPermissions.ManageTerritories;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var looksUpAnAddress = GeoAIToolBase.ReadJson(context.Arguments, "address") is not null ||
            GeoAIToolBase.ReadString(context.Arguments, "text") is not null;

        return !looksUpAnAddress || await AuthorizationService.AuthorizeAsync(context.User, GeoPermissions.ManageGeoSettings)
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse("Nothing was searched: looking up a street address with the maps provider of the site needs the permission to manage the maps and geocoding settings. Give a latitude and longitude, or a postal code.");
    }
}
