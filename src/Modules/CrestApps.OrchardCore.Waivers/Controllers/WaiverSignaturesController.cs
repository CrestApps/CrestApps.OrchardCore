using System.Security.Claims;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using CrestApps.OrchardCore.Waivers.Services;
using CrestApps.OrchardCore.Waivers.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Waivers.Controllers;

/// <summary>
/// The admin pages of signed waivers: the list, one signature, and withdrawing one.
/// </summary>
[Admin]
public sealed class WaiverSignaturesController : Controller
{
    private const string ShowCurrent = "current";
    private const string ShowAll = "all";

    private readonly WaiverSignatureStore _signatureStore;
    private readonly WaiverDocumentStore _documentStore;
    private readonly IWaiverSignatureService _signatureService;
    private readonly IWaiverComplianceService _complianceService;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="WaiverSignaturesController"/> class.
    /// </summary>
    public WaiverSignaturesController(
        WaiverSignatureStore signatureStore,
        WaiverDocumentStore documentStore,
        IWaiverSignatureService signatureService,
        IWaiverComplianceService complianceService,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<WaiverSignaturesController> htmlLocalizer,
        IStringLocalizer<WaiverSignaturesController> stringLocalizer)
    {
        _signatureStore = signatureStore;
        _documentStore = documentStore;
        _signatureService = signatureService;
        _complianceService = complianceService;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the signatures, newest first.
    /// </summary>
    [Admin("waivers/signatures", "WaiverSignaturesIndex")]
    public async Task<IActionResult> Index(
        WaiverSignaturesListOptions options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, WaiversPermissions.ViewWaiverSignatures))
        {
            return Forbid();
        }

        options ??= new WaiverSignaturesListOptions();

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, signatures) = await _signatureStore.PageAsync(new WaiverSignatureFilter
        {
            DocumentId = options.DocumentId,
            Search = options.Search,
            IncludeWithdrawn = options.ShowWithdrawn,
        }, pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);

        var routeData = new RouteData();

        if (!string.IsNullOrEmpty(options.Search))
        {
            routeData.Values.TryAdd("Options.Search", options.Search);
        }

        if (!string.IsNullOrEmpty(options.DocumentId))
        {
            routeData.Values.TryAdd("Options.DocumentId", options.DocumentId);
        }

        if (options.ShowWithdrawn)
        {
            routeData.Values.TryAdd("Options.ShowWithdrawn", true);
        }

        var documents = (await _documentStore.GetAllAsync(HttpContext.RequestAborted))
            .OrderBy(document => document.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        var model = new WaiverSignaturesIndexViewModel
        {
            Options = options,
            List = new AdminListContext<WaiverSignature>
            {
                Source = signatures,
                Pager = await shapeFactory.PagerAsync(pager, count, routeData),
                ToolbarActions = await shapeFactory.CreateAsync<WaiverSignaturesFiltersViewModel>("WaiverSignaturesFilters", filters =>
                {
                    filters.DocumentOptions =
                    [
                        new SelectListItem(S["All waivers"], string.Empty, string.IsNullOrEmpty(options.DocumentId)),
                        .. documents.Select(document => new SelectListItem(document.Name, document.ItemId, document.ItemId == options.DocumentId)),
                    ];
                    filters.ShowOptions =
                    [
                        new SelectListItem(S["Standing signatures"], ShowCurrent, !options.ShowWithdrawn),
                        new SelectListItem(S["Withdrawn too"], ShowAll, options.ShowWithdrawn),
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
    [Admin("waivers/signatures", "WaiverSignaturesIndex")]
    public async Task<IActionResult> IndexFilterPost(WaiverSignaturesIndexViewModel model, string show)
    {
        if (!await _authorizationService.AuthorizeAsync(User, WaiversPermissions.ViewWaiverSignatures))
        {
            return Forbid();
        }

        return RedirectToAction(nameof(Index), new RouteValueDictionary
        {
            { "Options.Search", model.Options?.Search },
            { "Options.DocumentId", model.Options?.DocumentId },
            { "Options.ShowWithdrawn", show == ShowAll ? true : null },
        });
    }

    /// <summary>
    /// Shows a signature, the text signed and where the person stands with the document now.
    /// </summary>
    [Admin("waivers/signatures/{id}", "WaiverSignaturesDetails")]
    public async Task<IActionResult> Details(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, WaiversPermissions.ViewWaiverSignatures))
        {
            return Forbid();
        }

        var model = await BuildDetailsAsync(id);

        return model is null ? NotFound() : View(model);
    }

    /// <summary>
    /// Withdraws a signature, such as a consent the person takes back. The record stays.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Details))]
    [Admin("waivers/signatures/{id}", "WaiverSignaturesDetails")]
    public async Task<IActionResult> Withdraw(string id, string reason)
    {
        if (!await _authorizationService.AuthorizeAsync(User, WaiversPermissions.ManageWaiverSignatures))
        {
            return Forbid();
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            ModelState.AddModelError(nameof(WaiverSignatureDetailsViewModel.Reason), S["Say why the signature is withdrawn."]);

            var model = await BuildDetailsAsync(id);

            return model is null ? NotFound() : View(model);
        }

        var signature = await _signatureService.WithdrawAsync(id, User.FindFirstValue(ClaimTypes.NameIdentifier), reason, HttpContext.RequestAborted);

        if (signature is null)
        {
            await _notifier.WarningAsync(H["The signature was not found, or was withdrawn already."]);
        }
        else
        {
            await _notifier.SuccessAsync(H["The signature of {0} has been withdrawn.", signature.SignedForName]);
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    private async Task<WaiverSignatureDetailsViewModel> BuildDetailsAsync(string id)
    {
        var signature = string.IsNullOrWhiteSpace(id) ? null : await _signatureStore.FindByIdAsync(id, HttpContext.RequestAborted);

        if (signature is null)
        {
            return null;
        }

        var document = await _documentStore.FindByIdAsync(signature.DocumentId, HttpContext.RequestAborted);
        WaiverStanding standing = null;

        if (document is not null)
        {
            var compliance = await _complianceService.CheckAsync(signature.SignedFor, [document.ItemId], HttpContext.RequestAborted);
            standing = compliance.Standings.Count > 0 ? compliance.Standings[0] : null;
        }

        return new WaiverSignatureDetailsViewModel
        {
            Row = new WaiverSignatureRow
            {
                Signature = signature,
                Document = document,
                Standing = standing,
            },
            Version = document?.GetVersion(signature.VersionNumber),
            WithdrawnByName = await GetUserNameAsync(signature.WithdrawnByUserId),
            CanWithdraw = signature.WithdrawnUtc is null && await _authorizationService.AuthorizeAsync(User, WaiversPermissions.ManageWaiverSignatures),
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
