using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Waivers.SigningLinks;

/// <summary>
/// Adds <b>Request a signature</b> to the actions of a waiver that can be signed, in both admin list layouts.
/// </summary>
internal sealed class WaiverDocumentSigningLinkDisplayDriver : DisplayDriver<WaiverDocument>
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    public WaiverDocumentSigningLinkDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
    }

    /// <inheritdoc/>
    public override IDisplayResult Display(WaiverDocument document, BuildDisplayContext context)
    {
        if (context.DisplayType is not OrchardCoreConstants.DisplayType.SummaryAdmin and not OrchardCoreConstants.DisplayType.SummaryAdminGrid
            || !document.CanBeSigned())
        {
            return null;
        }

        return View("WaiverDocument_RequestSignature_SummaryAdmin", document)
            .Location("ActionsMenu:5")
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, WaiversPermissions.ManageWaiverSignatures));
    }
}
