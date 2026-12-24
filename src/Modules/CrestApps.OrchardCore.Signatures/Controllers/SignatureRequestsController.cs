using System.Security.Claims;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures.Core.FollowUps;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Signatures.ViewModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Signatures.Controllers;

/// <summary>
/// The admin pages of signature requests: the list, one request with its evidence, revoking one, sending a new link,
/// trying again what failed after an answer, and downloading the signed copy. A request holds a document of a record, so
/// all but the list also need the right to read that record's files.
/// </summary>
[Admin]
public sealed class SignatureRequestsController : Controller
{
    // More than the longest reason that is kept needs, also when the form writes every character as nine.
    private const int MaxFormValueLength = 32 * 1024;

    private readonly SignatureRequestStore _store;
    private readonly ISignatureRequestService _requests;
    private readonly IAssentEvidenceFactory _evidence;
    private readonly ISignatureCertificateService _certificates;
    private readonly SignatureFollowUps _followUps;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAttachmentAccessService _access;
    private readonly IClock _clock;
    private readonly INotifier _notifier;
    private readonly ILogger _logger;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SignatureRequestsController"/> class.
    /// </summary>
    public SignatureRequestsController(
        SignatureRequestStore store,
        ISignatureRequestService requests,
        IAssentEvidenceFactory evidence,
        ISignatureCertificateService certificates,
        SignatureFollowUps followUps,
        IAuthorizationService authorizationService,
        IAttachmentAccessService access,
        IClock clock,
        INotifier notifier,
        ILogger<SignatureRequestsController> logger,
        IHtmlLocalizer<SignatureRequestsController> htmlLocalizer,
        IStringLocalizer<SignatureRequestsController> stringLocalizer)
    {
        _store = store;
        _requests = requests;
        _evidence = evidence;
        _certificates = certificates;
        _followUps = followUps;
        _authorizationService = authorizationService;
        _access = access;
        _clock = clock;
        _notifier = notifier;
        _logger = logger;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the signature requests, newest first.
    /// </summary>
    [Admin("signatures/requests", "SignatureRequestsIndex")]
    public async Task<IActionResult> Index(
        SignatureRequestsListOptions options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SignaturesPermissions.ViewSignatureRequests))
        {
            return Forbid();
        }

        options ??= new SignatureRequestsListOptions();

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, requests) = await _store.PageAsync(new SignatureRequestFilter
        {
            Status = options.Status,
            Search = options.Search,
        }, _clock.UtcNow, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);

        var routeData = new RouteData();

        if (!string.IsNullOrEmpty(options.Search))
        {
            routeData.Values.TryAdd("Options.Search", options.Search);
        }

        if (options.Status is not null)
        {
            routeData.Values.TryAdd("Options.Status", options.Status);
        }

        var model = new SignatureRequestsIndexViewModel
        {
            Options = options,
            List = new AdminListContext<SignatureRequest>
            {
                Source = requests,
                Pager = await shapeFactory.PagerAsync(pager, count, routeData),
                ToolbarActions = await shapeFactory.CreateAsync<SignatureRequestsFiltersViewModel>("SignatureRequestsFilters", filters =>
                {
                    filters.StatusOptions =
                    [
                        new SelectListItem(S["All statuses"], string.Empty, options.Status is null),
                        new SelectListItem(S["Waiting to be signed"], nameof(SignatureRequestStatus.Pending), options.Status == SignatureRequestStatus.Pending),
                        new SelectListItem(S["Signed"], nameof(SignatureRequestStatus.Signed), options.Status == SignatureRequestStatus.Signed),
                        new SelectListItem(S["Declined"], nameof(SignatureRequestStatus.Declined), options.Status == SignatureRequestStatus.Declined),
                        new SelectListItem(S["Expired"], nameof(SignatureRequestStatus.Expired), options.Status == SignatureRequestStatus.Expired),
                        new SelectListItem(S["Revoked"], nameof(SignatureRequestStatus.Revoked), options.Status == SignatureRequestStatus.Revoked),
                    ];
                }),
            },
        };

        return View(model);
    }

    /// <summary>
    /// Applies the list's search and filters.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("signatures/requests", "SignatureRequestsIndex")]
    public async Task<IActionResult> IndexFilterPost(SignatureRequestsIndexViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SignaturesPermissions.ViewSignatureRequests))
        {
            return Forbid();
        }

        return RedirectToAction(nameof(Index), new RouteValueDictionary
        {
            { "Options.Search", model.Options?.Search },
            { "Options.Status", model.Options?.Status },
        });
    }

    /// <summary>
    /// Shows a request, the document, and the evidence of its signature.
    /// </summary>
    [Admin("signatures/requests/{id}", "SignatureRequestsDetails")]
    public async Task<IActionResult> Details(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SignaturesPermissions.ViewSignatureRequests))
        {
            return Forbid();
        }

        var request = await FindAsync(id);

        if (request is null)
        {
            return NotFound();
        }

        if (!await CanReadAsync(request))
        {
            return Forbid();
        }

        return View(await BuildDetailsAsync(request));
    }

    /// <summary>
    /// Revokes a request that is waiting to be signed: its link stops working.
    /// </summary>
    [HttpPost]
    [Admin("signatures/requests/{id}/revoke", "SignatureRequestsRevoke")]
    [RequestFormLimits(ValueLengthLimit = MaxFormValueLength)]
    public async Task<IActionResult> Revoke(string id, string reason)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SignaturesPermissions.ManageSignatureRequests))
        {
            return Forbid();
        }

        var request = await FindAsync(id);

        if (request is null)
        {
            return NotFound();
        }

        if (!await CanReadAsync(request) || !await CanManageForOwnerAsync(request))
        {
            return Forbid();
        }

        var result = await _requests.RevokeAsync(id, User.FindFirstValue(ClaimTypes.NameIdentifier), reason, HttpContext.RequestAborted);

        if (result.Request is null)
        {
            return NotFound();
        }

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["The request has been revoked. Its link no longer works."]);
        }
        else
        {
            foreach (var error in result.Errors)
            {
                await _notifier.WarningAsync(H["{0}", error]);
            }
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// Makes a new signing link for a request, which replaces the old one and starts a new expiry, and e-mails it when
    /// the signer has an e-mail address.
    /// </summary>
    [HttpPost]
    [Admin("signatures/requests/{id}/new-link", "SignatureRequestsNewLink")]
    public async Task<IActionResult> NewLink(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SignaturesPermissions.ManageSignatureRequests))
        {
            return Forbid();
        }

        var request = await FindAsync(id);

        if (request is null)
        {
            return NotFound();
        }

        if (!await CanReadAsync(request) || !await CanManageForOwnerAsync(request))
        {
            return Forbid();
        }

        var result = await _requests.RenewLinkAsync(id, sendEmail: !string.IsNullOrEmpty(request.Signer.Email), HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                await _notifier.WarningAsync(H["{0}", error]);
            }

            return RedirectToAction(nameof(Details), new { id });
        }

        if (!result.EmailSent)
        {
            try
            {
                foreach (var owner in GetOwnerProviders(result.Request))
                {
                    await owner.LinkShownAsync(result.Request, User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted);
                }
            }
            catch (Exception exception) when (!exception.IsFatal() && !HttpContext.RequestAborted.IsCancellationRequested)
            {
                _logger.LogWarning(exception, "The new link of the signature request '{RequestId}' could not be written down as shown, so it was not shown.", id.SanitizeLogValue());
                await _notifier.WarningAsync(H["The signing link can't be shown right now. Make a new link in a moment."]);

                return RedirectToAction(nameof(Details), new { id });
            }
        }

        await _notifier.SuccessAsync(result.EmailSent
            ? H["A new link was sent to {0}. The old link no longer works.", result.Request.Signer.Email]
            : H["A new link was made. The old link no longer works. Copy the link below and send it to the signer."]);

        var model = await BuildDetailsAsync(result.Request);
        model.NewSignUrl = result.EmailSent ? null : result.SignUrl;

        return View(nameof(Details), model);
    }

    /// <summary>
    /// Tries again now what has to follow a request's last change and is not done yet, such as its signed copy.
    /// </summary>
    [HttpPost]
    [Admin("signatures/requests/{id}/finish", "SignatureRequestsFinish")]
    public async Task<IActionResult> FinishFollowUps(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SignaturesPermissions.ManageSignatureRequests))
        {
            return Forbid();
        }

        var request = await FindAsync(id);

        if (request is null)
        {
            return NotFound();
        }

        if (!await CanReadAsync(request))
        {
            return Forbid();
        }

        if (await _followUps.RetryAsync(request, HttpContext.RequestAborted) == 0)
        {
            await _notifier.SuccessAsync(H["Everything after this request is done now."]);
        }
        else
        {
            await _notifier.WarningAsync(H["Not everything is done yet. The page says what is left and why."]);
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// Downloads the signed copy of a request: the document and its certificate of signature, as a PDF.
    /// </summary>
    [Admin("signatures/requests/{id}/signed-copy", "SignatureRequestsSignedCopy")]
    public async Task<IActionResult> SignedCopy(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, SignaturesPermissions.ViewSignatureRequests))
        {
            return Forbid();
        }

        var request = await FindAsync(id);

        if (request?.Evidence is null)
        {
            return NotFound();
        }

        if (!await CanReadAsync(request))
        {
            return Forbid();
        }

        var certificate = request.HasSignedCopy() ? await _certificates.GetAsync(request, HttpContext.RequestAborted) : null;

        if (certificate is null)
        {
            await _notifier.WarningAsync(H["There is no signed copy to download. The page says why."]);

            return RedirectToAction(nameof(Details), new { id });
        }

        return File(certificate.Content, "application/pdf", certificate.FileName);
    }

    private async Task<SignatureRequest> FindAsync(string id)
        => string.IsNullOrWhiteSpace(id) ? null : await _requests.FindAsync(id, HttpContext.RequestAborted);

    // The same rule as for the file of the signed copy: the page shows the same document and evidence.
    private Task<bool> CanReadAsync(SignatureRequest request)
        => _access.CanViewAsync(User, new RecordRef(SignaturesConstants.RecordKind, request.ItemId), HttpContext.RequestAborted);

    // The module that owns the record signed may ask for a permission of its own to revoke the request or make a new link.
    private async Task<bool> CanManageForOwnerAsync(SignatureRequest request)
    {
        foreach (var owner in GetOwnerProviders(request))
        {
            if (!await owner.CanManageAsync(User, request.Owner, HttpContext.RequestAborted))
            {
                return false;
            }
        }

        return true;
    }

    private IEnumerable<ISignatureOwnerProvider> GetOwnerProviders(SignatureRequest request)
        => HttpContext.RequestServices.GetServices<ISignatureOwnerProvider>()
            .Where(owner => string.Equals(owner.OwnerKind, request.Owner.Kind, StringComparison.Ordinal));

    private async Task<SignatureRequestDetailsViewModel> BuildDetailsAsync(SignatureRequest request)
    {
        var status = request.GetStatus(_clock.UtcNow);
        string addressText = null;

        if (request.Evidence is { } evidence)
        {
            addressText = _evidence.RevealAddress(evidence)
                ?? (evidence.Address is null ? S["Not kept"].Value : S["Kept as a hash, so it can be matched but not read"].Value);
        }

        var canManage = await _authorizationService.AuthorizeAsync(User, SignaturesPermissions.ManageSignatureRequests);

        return new SignatureRequestDetailsViewModel
        {
            Request = request,
            Integrity = await _certificates.VerifyAsync(request, HttpContext.RequestAborted),
            Outstanding = await _followUps.ListOutstandingAsync(request, HttpContext.RequestAborted),
            CanRetry = canManage,
            Status = status,
            Owner = await HttpContext.RequestServices.GetRequiredService<IRecordDirectory>().GetSummaryAsync(request.Owner, HttpContext.RequestAborted),
            AddressText = addressText,
            RevokedByName = await GetUserNameAsync(request.RevokedByUserId),
            OtherSignedInName = await GetUserNameAsync(request.Evidence?.OtherSignedInUserId),
            CanManage = canManage
                && status is (SignatureRequestStatus.Pending or SignatureRequestStatus.Expired)
                && await CanManageForOwnerAsync(request),
        };
    }

    private async Task<string> GetUserNameAsync(string userId)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        var userManager = HttpContext.RequestServices.GetService<UserManager<IUser>>();
        var user = userManager is null ? null : await userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return null;
        }

        var displayNames = HttpContext.RequestServices.GetService<IDisplayNameProvider>();

        return displayNames is null
            ? user.UserName
            : await displayNames.GetAsync(user, HttpContext.RequestAborted);
    }
}
