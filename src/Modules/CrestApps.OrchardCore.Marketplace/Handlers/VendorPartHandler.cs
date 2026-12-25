using System.Security.Claims;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Marketplace.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement.Handlers;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Marketplace.Handlers;

/// <summary>
/// Refuses a change of the vendor a product is sold for by a signed-in user who doesn't manage the marketplace, whatever
/// wrote it: the editor, the content API, an import or a restore. The vendor is who a sale's earnings are paid to, so only
/// someone who manages the marketplace sets it. The editor already leaves it alone for anyone else; this holds the other
/// paths to the same rule.
/// </summary>
internal sealed class VendorPartHandler : ProtectedPartHandlerBase<VendorPart, string>
{
    // Authorization handlers may need the content manager, which needs this handler.
    private readonly Lazy<IAuthorizationService> _authorizationService;

    public VendorPartHandler(
        ISession session,
        IHttpContextAccessor httpContextAccessor,
        IEnumerable<IUserAccessor> userAccessors,
        Lazy<IAuthorizationService> authorizationService,
        ILogger<VendorPartHandler> logger,
        IStringLocalizer<VendorPartHandler> stringLocalizer)
        : base(session, httpContextAccessor, userAccessors, logger, stringLocalizer)
    {
        _authorizationService = authorizationService;
    }

    protected override string GetValue(VendorPart part)
        => string.IsNullOrEmpty(part.VendorId) ? null : part.VendorId;

    protected override async Task ValidateAsync(ValidateContentContext context, ClaimsPrincipal user)
    {
        var vendorId = GetValue(context.ContentItem);

        if (string.Equals(vendorId, await GetStoredValueAsync(context.ContentItem), StringComparison.Ordinal) ||
            await _authorizationService.Value.AuthorizeAsync(user, MarketplacePermissions.ManageMarketplace))
        {
            return;
        }

        context.Fail(S["Only someone who manages the marketplace can change the vendor a product is sold for."], nameof(VendorPart.VendorId));
    }
}
