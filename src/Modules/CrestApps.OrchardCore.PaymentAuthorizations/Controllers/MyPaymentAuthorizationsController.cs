using System.Security.Claims;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;
using CrestApps.OrchardCore.Signatures;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Controllers;

/// <summary>
/// The pages where a payer sees, signs and revokes the authorizations of the parties they may pay for: themself, and the
/// accounts they manage the billing of. An authorization of anyone else doesn't exist here.
/// </summary>
[Authorize]
public sealed class MyPaymentAuthorizationsController : Controller
{
    // More than the longest reason that is kept needs, also when the form writes every character as nine.
    private const int MaxFormValueLength = 32 * 1024;

    private readonly IPaymentAuthorizationService _authorizations;
    private readonly PaymentAuthorizationRows _rows;
    private readonly IPartyMembershipService _membership;
    private readonly ISignatureRequestService _signatures;
    private readonly SignatureLinks _links;
    private readonly UserManager<IUser> _userManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IClock _clock;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="MyPaymentAuthorizationsController"/> class.
    /// </summary>
    public MyPaymentAuthorizationsController(
        IPaymentAuthorizationService authorizations,
        PaymentAuthorizationDescriptions descriptions,
        SiteCalendar calendar,
        IPartyMembershipService membership,
        ISignatureRequestService signatures,
        SignatureLinks links,
        UserManager<IUser> userManager,
        IAuthorizationService authorizationService,
        IClock clock,
        INotifier notifier,
        IHtmlLocalizer<MyPaymentAuthorizationsController> htmlLocalizer,
        IStringLocalizer<MyPaymentAuthorizationsController> stringLocalizer)
    {
        _authorizations = authorizations;
        _rows = new PaymentAuthorizationRows(descriptions, calendar);
        _membership = membership;
        _signatures = signatures;
        _links = links;
        _userManager = userManager;
        _authorizationService = authorizationService;
        _clock = clock;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    private string UserId
        => User.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>
    /// Lists the payer's authorizations: those to sign, those in force and those that ended.
    /// </summary>
    public async Task<IActionResult> Index()
    {
        if (!await CanManageOwnAsync())
        {
            return Forbid();
        }

        SetPrivateHeaders();

        var parties = await _membership.GetPartiesAsync(UserId, PartyAccess.Billing, HttpContext.RequestAborted);
        var submission = await CreateSubmissionAsync();
        var rows = new List<PaymentAuthorizationRow>();

        foreach (var authorization in await _authorizations.ListForPayersAsync(parties, HttpContext.RequestAborted))
        {
            var row = await _rows.CreateAsync(authorization);

            row.CanSign = row.Status == PaymentAuthorizationStatus.Pending
                && await FindSignableAsync(authorization, submission) is not null;
            rows.Add(row);
        }

        return View(new MyPaymentAuthorizationsViewModel
        {
            Waiting = [.. rows.Where(row => row.Status == PaymentAuthorizationStatus.Pending)],
            Active = [.. rows.Where(row => row.Status == PaymentAuthorizationStatus.Active)],
            Ended = [.. rows.Where(row => row.Status is not PaymentAuthorizationStatus.Pending and not PaymentAuthorizationStatus.Active)],
        });
    }

    /// <summary>
    /// Shows one of the payer's authorizations.
    /// </summary>
    /// <param name="id">The authorization.</param>
    public async Task<IActionResult> Details(string id)
    {
        if (!await CanManageOwnAsync())
        {
            return Forbid();
        }

        return await FindOwnAsync(id) is { } authorization
            ? await DetailsViewAsync(authorization, new MyPaymentAuthorizationViewModel())
            : NotFound();
    }

    /// <summary>
    /// Opens the signing page of an authorization that waits for this user's signature.
    /// </summary>
    /// <param name="id">The authorization.</param>
    [HttpPost]
    public async Task<IActionResult> Review(string id)
    {
        if (!await CanManageOwnAsync())
        {
            return Forbid();
        }

        if (await FindOwnAsync(id) is not { } authorization)
        {
            return NotFound();
        }

        if (authorization.Status != PaymentAuthorizationStatus.Pending
            || await FindSignableAsync(authorization, await CreateSubmissionAsync()) is not { } request)
        {
            await _notifier.WarningAsync(H["This authorization doesn't wait for your signature."]);

            return RedirectToRoute(PaymentAuthorizationsConstants.RouteNames.MyAuthorization, RouteFor(id));
        }

        string token;

        if (request.GetStatus(_clock.UtcNow) == SignatureRequestStatus.Pending)
        {
            token = _links.CreateToken(request);
        }
        else
        {
            // The link ran out. The person signed in is the one it was for, so they get a new one here.
            var renewed = await _signatures.RenewLinkAsync(request.ItemId, sendEmail: false, HttpContext.RequestAborted);

            if (!renewed.Succeeded)
            {
                foreach (var error in renewed.Errors)
                {
                    await _notifier.WarningAsync(H["{0}", error]);
                }

                return RedirectToRoute(PaymentAuthorizationsConstants.RouteNames.MyAuthorization, RouteFor(id));
            }

            token = renewed.Token;
        }

        SetPrivateHeaders();

        // The signing page moves the token out of the address as soon as it opens.
        return RedirectToRoute(SignaturesConstants.RouteNames.Sign, new
        {
            area = SignaturesConstants.Features.Signatures,
            controller = "Sign",
            action = "Index",
            token,
        });
    }

    /// <summary>
    /// Revokes an authorization in force, or refuses one that waits.
    /// </summary>
    /// <param name="id">The authorization.</param>
    /// <param name="model">The confirmation and the reason.</param>
    [HttpPost]
    [RequestFormLimits(ValueLengthLimit = MaxFormValueLength)]
    public async Task<IActionResult> Revoke(string id, MyPaymentAuthorizationViewModel model)
    {
        if (!await CanManageOwnAsync())
        {
            return Forbid();
        }

        if (await FindOwnAsync(id) is not { } authorization)
        {
            return NotFound();
        }

        if (!model.Confirm)
        {
            ModelState.AddModelError(nameof(model.Confirm), S["Check the box to confirm."]);

            return await DetailsViewAsync(authorization, model);
        }

        var result = await _authorizations.RevokeAsync(new PaymentAuthorizationRevoke
        {
            AuthorizationId = authorization.ItemId,
            UserId = UserId,
            ByPayer = true,
            Reason = model.Reason,
        }, HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            return await DetailsViewAsync(result.Authorization ?? authorization, model);
        }

        await _notifier.SuccessAsync(!result.Changed
            ? H["The authorization had ended already."]
            : result.Authorization.Status == PaymentAuthorizationStatus.Cancelled
                ? H["You refused the authorization. Nothing can be charged with it."]
                : H["The authorization is revoked. No new payment is taken with it."]);

        return RedirectToRoute(PaymentAuthorizationsConstants.RouteNames.MyAuthorization, RouteFor(id));
    }

    /// <summary>
    /// Downloads the signed copy.
    /// </summary>
    /// <param name="id">The authorization.</param>
    /// <param name="certificates">Reads the signed copy.</param>
    public async Task<IActionResult> SignedCopy(
        string id,
        [FromServices] ISignatureCertificateService certificates)
    {
        if (!await CanManageOwnAsync())
        {
            return Forbid();
        }

        if (await FindOwnAsync(id) is not { } authorization
            || await _signatures.FindAsync(authorization.SignatureRequestId, HttpContext.RequestAborted) is not { Evidence: not null } request)
        {
            return NotFound();
        }

        if (await certificates.GetAsync(request, HttpContext.RequestAborted) is not { } certificate)
        {
            await _notifier.WarningAsync(H["No PDF copy is available. The text on this page is what was signed."]);

            return RedirectToRoute(PaymentAuthorizationsConstants.RouteNames.MyAuthorization, RouteFor(id));
        }

        SetPrivateHeaders();

        return File(certificate.Content, "application/pdf", certificate.FileName);
    }

    private async Task<IActionResult> DetailsViewAsync(PaymentAuthorization authorization, MyPaymentAuthorizationViewModel model)
    {
        SetPrivateHeaders();

        model.Row = await _rows.CreateAsync(authorization);
        model.Row.CanSign = model.Row.Status == PaymentAuthorizationStatus.Pending
            && await FindSignableAsync(authorization, await CreateSubmissionAsync()) is not null;
        model.IsSigned = authorization.GrantedUtc is not null;
        model.HasSignedCopy = model.IsSigned
            && (await _signatures.FindAsync(authorization.SignatureRequestId, HttpContext.RequestAborted))?.HasSignedCopy() == true;

        return View(nameof(Details), model);
    }

    // Someone else's authorization and one that doesn't exist look the same.
    private async Task<PaymentAuthorization> FindOwnAsync(string id)
        => await _authorizations.FindAsync(id, HttpContext.RequestAborted) is { } authorization
            && await _membership.IsMemberAsync(authorization.Payer, UserId, PartyAccess.Billing, HttpContext.RequestAborted)
                ? authorization
                : null;

    // Billing access alone doesn't let a user sign for another: only the person asked can.
    private async Task<SignatureRequest> FindSignableAsync(PaymentAuthorization authorization, SignatureSubmission submission)
        => await _signatures.FindAsync(authorization.SignatureRequestId, HttpContext.RequestAborted) is { } request
            && request.GetStatus(_clock.UtcNow) is SignatureRequestStatus.Pending or SignatureRequestStatus.Expired
            && !DefaultSignatureRequestService.IsWrongPerson(request, submission)
                ? request
                : null;

    private async Task<SignatureSubmission> CreateSubmissionAsync()
    {
        var user = await _userManager.GetUserAsync(User);

        return new SignatureSubmission
        {
            UserId = UserId,
            UserEmail = user is null ? null : await _userManager.GetEmailAsync(user),
        };
    }

    private Task<bool> CanManageOwnAsync()
        => _authorizationService.AuthorizeAsync(User, PaymentAuthorizationsPermissions.ManageOwnPaymentAuthorizations);

    private void SetPrivateHeaders()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers["Referrer-Policy"] = "no-referrer";
    }

    private static object RouteFor(string id)
        => new
        {
            area = PaymentAuthorizationsConstants.Features.PaymentAuthorizations,
            controller = "MyPaymentAuthorizations",
            action = "Details",
            id,
        };
}
