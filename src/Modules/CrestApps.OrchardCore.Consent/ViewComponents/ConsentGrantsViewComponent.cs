using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.Consent.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Consent.ViewComponents;

/// <summary>
/// Shows the consents a person gave on the page of their record. Other modules invoke it by name
/// (<c>ConsentGrants</c>) with the person's addresses. A user without the permission sees nothing.
/// </summary>
public sealed class ConsentGrantsViewComponent : ViewComponent
{
    private readonly IConsentGrantService _grants;
    private readonly IAuthorizationService _authorizationService;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsentGrantsViewComponent"/> class.
    /// </summary>
    /// <param name="grants">The consent records.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="clock">The clock.</param>
    public ConsentGrantsViewComponent(
        IConsentGrantService grants,
        IAuthorizationService authorizationService,
        IClock clock)
    {
        _grants = grants;
        _authorizationService = authorizationService;
        _clock = clock;
    }

    /// <summary>
    /// Renders the card.
    /// </summary>
    /// <param name="addresses">The person's phone numbers in E.164 form and e-mail addresses.</param>
    /// <param name="contactKind">The kind of the record, one of <see cref="ConsentContactKinds"/>.</param>
    /// <param name="contactId">The record's id.</param>
    public async Task<IViewComponentResult> InvokeAsync(IEnumerable<string> addresses, string contactKind, string contactId)
    {
        if (!await _authorizationService.AuthorizeAsync(HttpContext.User, ConsentPermissions.ViewConsentGrants))
        {
            return Content(string.Empty);
        }

        var known = (addresses ?? []).Where(address => !string.IsNullOrWhiteSpace(address)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var grants = new Dictionary<string, ConsentGrant>(StringComparer.Ordinal);

        foreach (var address in known)
        {
            foreach (var grant in await _grants.FindAsync(address, HttpContext.RequestAborted))
            {
                grants[grant.ItemId] = grant;
            }
        }

        return View(new ConsentGrantsCardViewModel
        {
            Grants = [.. grants.Values.OrderByDescending(grant => grant.GivenUtc).Select(grant => (grant, grant.GetState(_clock.UtcNow)))],
            ContactKind = contactKind,
            ContactId = contactId,
            Address = known.FirstOrDefault(),
            ReturnUrl = HttpContext.Request.GetEncodedPathAndQuery(),
            CanManage = await _authorizationService.AuthorizeAsync(HttpContext.User, ConsentPermissions.ManageConsentGrants),
        });
    }
}
