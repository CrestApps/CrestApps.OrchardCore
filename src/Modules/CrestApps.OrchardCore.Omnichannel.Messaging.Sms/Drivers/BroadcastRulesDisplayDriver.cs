using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.OutboundRules;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Drivers;

/// <summary>
/// Links a broadcast of texts to the check of its recipients against the calling rules.
/// </summary>
internal sealed class BroadcastRulesDisplayDriver : DisplayDriver<MessagingBroadcast>
{
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="BroadcastRulesDisplayDriver"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="httpContextAccessor">The user who looks at the list.</param>
    public BroadcastRulesDisplayDriver(
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor)
    {
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc/>
    public override IDisplayResult Display(MessagingBroadcast broadcast, BuildDisplayContext context)
    {
        if (broadcast.Channel != OmnichannelConstants.Channels.Sms ||
            context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        return View("MessagingBroadcast_RulesMenuItem_SummaryAdmin", broadcast)
            .Location("ActionsMenu:5")
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, OutboundRulesPermissions.ViewOutboundDecisions));
    }
}
