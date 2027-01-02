using CrestApps.Core.Security;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Users.Core.Handlers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Subscriptions.Handlers;

/// <summary>
/// The roles a subscription plan grants are chosen only by someone who may assign roles to users, as in its editor,
/// also when the plan is saved through the content API or an import.
/// </summary>
public sealed class SubscriptionEntitlementPartRolesHandler : GrantedRolesPartHandler<SubscriptionEntitlementPart>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionEntitlementPartRolesHandler"/> class.
    /// </summary>
    /// <param name="session">The session the content manager uses.</param>
    /// <param name="httpContextAccessor">The HTTP context accessor, for the signed-in user saving the plan.</param>
    /// <param name="userAccessors">The user accessors, for the caller of a chat that runs without a request.</param>
    /// <param name="authorizationService">The authorization service, resolved lazily.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SubscriptionEntitlementPartRolesHandler(
        ISession session,
        IHttpContextAccessor httpContextAccessor,
        IEnumerable<IUserAccessor> userAccessors,
        Lazy<IAuthorizationService> authorizationService,
        ILogger<SubscriptionEntitlementPartRolesHandler> logger,
        IStringLocalizer<SubscriptionEntitlementPartRolesHandler> stringLocalizer)
        : base(session, httpContextAccessor, userAccessors, authorizationService, logger, stringLocalizer)
    {
    }

    /// <inheritdoc/>
    protected override IEnumerable<string> GetRoleNames(SubscriptionEntitlementPart part)
        => part.RoleNames;
}
