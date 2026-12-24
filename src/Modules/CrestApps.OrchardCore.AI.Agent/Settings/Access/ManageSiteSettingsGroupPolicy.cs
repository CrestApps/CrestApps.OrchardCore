using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.AI.Agent.Settings.Access;

/// <summary>
/// Checks the permission to manage the settings page a call names, as that page does. Many settings pages have a
/// permission of their own.
/// </summary>
internal sealed class ManageSiteSettingsGroupPolicy : AIToolPermissionPolicy
{
    private readonly IOptions<SiteSettingsPermissionOptions> _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="ManageSiteSettingsGroupPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="options">The permissions of the settings pages.</param>
    public ManageSiteSettingsGroupPolicy(
        IAuthorizationService authorizationService,
        IOptions<SiteSettingsPermissionOptions> options)
        : base(authorizationService)
    {
        _options = options;
    }

    /// <inheritdoc/>
    public override Permission Permission => SettingsPermissions.ManageGroupSettings;

    /// <inheritdoc/>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        if (await AuthorizationService.AuthorizeAsync(user, Permission))
        {
            return true;
        }

        foreach (var permission in _options.Value.GroupPermissions.Values.SelectMany(permissions => permissions))
        {
            if (await AuthorizationService.AuthorizeAsync(user, permission))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!context.Arguments.TryGetFirstString("groupId", out var groupId) || string.IsNullOrWhiteSpace(groupId))
        {
            return AIToolAccessDecision.Refuse("The groupId argument is required. Use listSiteSettingsGroups to get the IDs.");
        }

        // The page is the resource. It must be passed as an object: a text would name an authorization policy.
        return await AuthorizationService.AuthorizeAsync(context.User, Permission, (object)groupId.Trim())
            ? AIToolAccessDecision.Allow()
            : AIToolAccessDecision.Refuse($"The current user may not manage a settings page with the ID '{groupId}'. Use listSiteSettingsGroups to get the pages they may open.");
    }
}
