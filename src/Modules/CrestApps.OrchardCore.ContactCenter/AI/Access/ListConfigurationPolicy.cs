using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ContactCenter.AI.Access;

/// <summary>
/// Checks what the caller may read of the contact center's configuration. Whoever may monitor the contact center gets the
/// names of the queues and campaigns they oversee, as on the live dashboard. The settings need the permission of the admin
/// page that shows them: the dialer profiles the one to manage the dialer, a queue's settings the one to manage queues.
/// </summary>
internal sealed class ListConfigurationPolicy : AIToolPermissionPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ListConfigurationPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    public ListConfigurationPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => ContactCenterPermissions.MonitorContactCenter;

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Refuse();
        }

        var access = new ConfigurationAccess(
            DialerProfiles: await AuthorizationService.AuthorizeAsync(context.User, ContactCenterPermissions.ManageDialer),
            QueueSettings: await AuthorizationService.AuthorizeAsync(context.User, ContactCenterPermissions.ManageQueues));

        return ListConfigurationTool.ReadSection(context.Arguments) == ListConfigurationTool.ProfilesSection && !access.DialerProfiles
            ? AIToolAccessDecision.Refuse("The current user may not see the dialer profiles: that needs the permission to manage the contact center dialer.")
            : AIToolAccessDecision.Allow(access);
    }
}
