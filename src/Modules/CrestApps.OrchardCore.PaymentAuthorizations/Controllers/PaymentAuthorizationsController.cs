using System.Security.Claims;
using CrestApps.Core.Support;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Core.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.PaymentAuthorizations.ViewModels;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Signatures;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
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
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.PaymentAuthorizations.Controllers;

/// <summary>
/// The admin pages of payment authorizations: the list, one authorization with its evidence, asking a payer for one,
/// sending a new link and revoking one.
/// </summary>
[Admin]
public sealed class PaymentAuthorizationsController : Controller
{
    // More than the longest reason that is kept needs, also when the form writes every character as nine.
    private const int MaxFormValueLength = 32 * 1024;

    private const int UsesShown = 20;
    private const int MaxMembersRead = 50;
    private const string DefaultCurrency = "USD";

    private readonly PaymentAuthorizationStore _store;
    private readonly IPaymentAuthorizationService _authorizations;
    private readonly PaymentAuthorizationRows _rows;
    private readonly PaymentAuthorizationDescriptions _descriptions;
    private readonly SiteCalendar _calendar;
    private readonly ISignatureRequestService _signatures;
    private readonly IPartyDirectory _parties;
    private readonly IRecordDirectory _records;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;
    private readonly ILogger _logger;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PaymentAuthorizationsController"/> class.
    /// </summary>
    public PaymentAuthorizationsController(
        PaymentAuthorizationStore store,
        IPaymentAuthorizationService authorizations,
        PaymentAuthorizationDescriptions descriptions,
        SiteCalendar calendar,
        ISignatureRequestService signatures,
        IPartyDirectory parties,
        IRecordDirectory records,
        IAuthorizationService authorizationService,
        INotifier notifier,
        ILogger<PaymentAuthorizationsController> logger,
        IHtmlLocalizer<PaymentAuthorizationsController> htmlLocalizer,
        IStringLocalizer<PaymentAuthorizationsController> stringLocalizer)
    {
        _store = store;
        _authorizations = authorizations;
        _descriptions = descriptions;
        _calendar = calendar;
        _rows = new PaymentAuthorizationRows(descriptions, calendar);
        _signatures = signatures;
        _parties = parties;
        _records = records;
        _authorizationService = authorizationService;
        _notifier = notifier;
        _logger = logger;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    private string UserId
        => User.FindFirstValue(ClaimTypes.NameIdentifier);

    /// <summary>
    /// Lists the authorizations, newest first.
    /// </summary>
    [Admin("payment-authorizations", "PaymentAuthorizationsIndex")]
    public async Task<IActionResult> Index(
        PaymentAuthorizationsListOptions options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, PaymentAuthorizationsPermissions.ViewPaymentAuthorizations))
        {
            return Forbid();
        }

        options ??= new PaymentAuthorizationsListOptions();

        var payer = PartyRef.TryParse(options.Payer, out var party) ? party : default;

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, authorizations) = await _store.PageAsync(new PaymentAuthorizationFilter
        {
            Search = options.Search,
            Status = options.Status,
            Rail = options.Rail,
            Payer = payer,
        }, await _calendar.GetTodayAsync(), pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);

        var routeData = new RouteData();

        foreach (var (key, value) in ToRouteValues(options))
        {
            if (value is not null)
            {
                routeData.Values.TryAdd(key, value);
            }
        }

        return View(new PaymentAuthorizationsIndexViewModel
        {
            Options = options,
            PayerName = payer.IsEmpty ? null : await _parties.GetNameAsync(payer, HttpContext.RequestAborted) ?? S["a payer who no longer exists"].Value,
            CanManage = await _authorizationService.AuthorizeAsync(User, PaymentAuthorizationsPermissions.ManagePaymentAuthorizations),
            List = new AdminListContext<PaymentAuthorization>
            {
                Source = authorizations,
                Pager = await shapeFactory.PagerAsync(pager, count, routeData),
                ToolbarActions = await shapeFactory.CreateAsync<PaymentAuthorizationsFiltersViewModel>("PaymentAuthorizationsFilters", filters =>
                {
                    filters.StatusOptions =
                    [
                        new SelectListItem(S["All statuses"], string.Empty, options.Status is null),
                        new SelectListItem(S["Waiting to be signed"], nameof(PaymentAuthorizationStatus.Pending), options.Status == PaymentAuthorizationStatus.Pending),
                        new SelectListItem(S["Active"], nameof(PaymentAuthorizationStatus.Active), options.Status == PaymentAuthorizationStatus.Active),
                        new SelectListItem(S["Revoked"], nameof(PaymentAuthorizationStatus.Revoked), options.Status == PaymentAuthorizationStatus.Revoked),
                        new SelectListItem(S["Expired"], nameof(PaymentAuthorizationStatus.Expired), options.Status == PaymentAuthorizationStatus.Expired),
                        new SelectListItem(S["Not granted"], nameof(PaymentAuthorizationStatus.Cancelled), options.Status == PaymentAuthorizationStatus.Cancelled),
                    ];
                    filters.RailOptions =
                    [
                        new SelectListItem(S["All payment methods"], string.Empty, string.IsNullOrEmpty(options.Rail)),
                        .. _descriptions.GetRails().Select(rail => new SelectListItem(rail.Value, rail.Key, string.Equals(options.Rail, rail.Key, StringComparison.Ordinal))),
                    ];
                }),
            },
        });
    }

    /// <summary>
    /// Applies the list's search and filters.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("payment-authorizations", "PaymentAuthorizationsIndex")]
    public async Task<IActionResult> IndexFilterPost(PaymentAuthorizationsIndexViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, PaymentAuthorizationsPermissions.ViewPaymentAuthorizations))
        {
            return Forbid();
        }

        return RedirectToAction(nameof(Index), ToRouteValues(model.Options ?? new PaymentAuthorizationsListOptions()));
    }

    /// <summary>
    /// Shows the form that asks a payer for an authorization.
    /// </summary>
    [Admin("payment-authorizations/request", "PaymentAuthorizationsRequest")]
    public async Task<IActionResult> Create(
        string payer,
        [FromServices] IDisplayManager<RequestPaymentAuthorizationViewModel> displayManager,
        [FromServices] IUpdateModelAccessor updateModelAccessor,
        [FromServices] IPartyBillingProfileService profiles)
    {
        if (!await _authorizationService.AuthorizeAsync(User, PaymentAuthorizationsPermissions.ManagePaymentAuthorizations))
        {
            return Forbid();
        }

        var model = new RequestPaymentAuthorizationViewModel
        {
            Currency = DefaultCurrency,
        };

        if (PartyRef.TryParse(payer, out var party))
        {
            var profile = await profiles.GetAsync(party, HttpContext.RequestAborted);

            model.Payer = party.ToString();
            model.SignerName = profile?.Contact?.Name;
            model.SignerEmail = profile?.Contact?.Email;
            model.Currency = profile?.Currency ?? DefaultCurrency;
        }

        model.Editor = await displayManager.BuildEditorAsync(model, updateModelAccessor.ModelUpdater, isNew: true);

        return View(model);
    }

    /// <summary>
    /// Asks a payer for an authorization.
    /// </summary>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("payment-authorizations/request", "PaymentAuthorizationsRequest")]
    public async Task<IActionResult> CreatePost(
        [FromServices] IDisplayManager<RequestPaymentAuthorizationViewModel> displayManager,
        [FromServices] IUpdateModelAccessor updateModelAccessor,
        [FromServices] IPartyBillingProfileService profiles)
    {
        if (!await _authorizationService.AuthorizeAsync(User, PaymentAuthorizationsPermissions.ManagePaymentAuthorizations))
        {
            return Forbid();
        }

        var model = new RequestPaymentAuthorizationViewModel();
        model.Editor = await displayManager.UpdateEditorAsync(model, updateModelAccessor.ModelUpdater, isNew: true);

        if (!PartyRef.TryParse(model.Payer, out var payer))
        {
            ModelState.AddModelError(nameof(model.Payer), S["Choose who pays."]);
        }

        if (model.MaxAmount is null or <= 0)
        {
            ModelState.AddModelError(nameof(model.MaxAmount), S["Enter the largest amount one payment may take."]);
        }

        var source = await ReadSourceAsync(model);

        if (!ModelState.IsValid)
        {
            return View(nameof(Create), model);
        }

        var contact = string.IsNullOrWhiteSpace(model.SignerName) || string.IsNullOrWhiteSpace(model.SignerEmail)
            ? (await profiles.GetAsync(payer, HttpContext.RequestAborted))?.Contact
            : null;
        var signerEmail = string.IsNullOrWhiteSpace(model.SignerEmail) ? contact?.Email : model.SignerEmail.Trim();
        var isBankDebit = string.Equals(model.Rail, PaymentAuthorizationsConstants.Rails.BankDebit, StringComparison.Ordinal);

        var result = await _authorizations.RequestAsync(new PaymentAuthorizationCreate
        {
            Payer = payer,
            Rail = model.Rail,
            MethodReference = model.MethodReference,
            MethodLabel = model.MethodLabel,
            Last4 = model.Last4,
            HolderType = isBankDebit ? model.HolderType : null,
            StandardEntryClass = isBankDebit ? model.StandardEntryClass : null,
            Scope = new PaymentAuthorizationScope
            {
                SourceScope = model.SourceScope,
                Source = source,
                SourceKind = model.SourceScope == PaymentAuthorizationSourceScope.Kind ? model.SourceKind : null,
                SourceDescription = model.SourceDescription,
                MaxAmount = model.MaxAmount.Value,
                Currency = model.Currency,
                Frequency = model.Frequency,
                MaxChargesPerPeriod = model.MaxChargesPerPeriod,
                StartDate = model.StartDate ?? default,
                EndDate = model.EndDate,
            },
            SignerName = string.IsNullOrWhiteSpace(model.SignerName) ? contact?.Name : model.SignerName,
            SignerEmail = signerEmail,
            SignerUserId = await FindSignerUserIdAsync(payer, signerEmail),
            Message = model.Message,
            SendEmail = model.SendEmail && !string.IsNullOrWhiteSpace(signerEmail),
            RequestedByUserId = UserId,
            RequestedByName = User.Identity?.Name,
        }, HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error);
            }

            return View(nameof(Create), model);
        }

        return await SentAsync(result.Authorization, result.SignUrl, result.EmailSent, model.SendEmail);
    }

    /// <summary>
    /// Shows an authorization with its evidence.
    /// </summary>
    [Admin("payment-authorizations/{id}", "PaymentAuthorizationsDetails")]
    public async Task<IActionResult> Details(
        string id,
        [FromServices] PaymentAuthorizationUseStore uses)
    {
        if (!await _authorizationService.AuthorizeAsync(User, PaymentAuthorizationsPermissions.ViewPaymentAuthorizations))
        {
            return Forbid();
        }

        var authorization = await _authorizations.FindAsync(id, HttpContext.RequestAborted);

        if (authorization is null)
        {
            return NotFound();
        }

        var row = await _rows.CreateAsync(authorization);
        var signature = await _signatures.FindAsync(authorization.SignatureRequestId, HttpContext.RequestAborted);

        return View(new PaymentAuthorizationDetailsViewModel
        {
            Row = row,
            Signature = signature,
            IsIntact = authorization.Text is null
                || (AssentHashing.Matches(authorization.Text, authorization.TextSha256)
                    && (signature?.Evidence is not { } evidence || AssentHashing.Matches(authorization.Text, evidence.DocumentSha256))),
            Source = authorization.Scope.Source.IsEmpty ? null : await _records.GetSummaryAsync(authorization.Scope.Source, HttpContext.RequestAborted),
            Uses = await uses.ListAsync(authorization.ItemId, UsesShown, HttpContext.RequestAborted),
            RevokedByName = await GetUserNameAsync(authorization.RevokedByUserId),
            LinkViews = await GetLinkViewsAsync(authorization),
            CanManage = row.Status is PaymentAuthorizationStatus.Pending or PaymentAuthorizationStatus.Active
                && await _authorizationService.AuthorizeAsync(User, PaymentAuthorizationsPermissions.ManagePaymentAuthorizations),
            CanViewSignature = signature is not null && await _authorizationService.AuthorizeAsync(User, SignaturesPermissions.ViewSignatureRequests),
        });
    }

    /// <summary>
    /// Makes a new signing link for an authorization that waits, which replaces the old one, and e-mails it.
    /// </summary>
    [HttpPost]
    [Admin("payment-authorizations/{id}/new-link", "PaymentAuthorizationsNewLink")]
    public async Task<IActionResult> NewLink(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, PaymentAuthorizationsPermissions.ManagePaymentAuthorizations))
        {
            return Forbid();
        }

        if (await _authorizations.FindAsync(id, HttpContext.RequestAborted) is not { } authorization)
        {
            return NotFound();
        }

        if (authorization.Status != PaymentAuthorizationStatus.Pending)
        {
            await _notifier.WarningAsync(H["Only an authorization that waits for a signature gets a new link."]);

            return RedirectToAction(nameof(Details), new { id });
        }

        var sendEmail = !string.IsNullOrEmpty(authorization.SignerEmail);
        var result = await _signatures.RenewLinkAsync(authorization.SignatureRequestId, sendEmail, HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                await _notifier.WarningAsync(H["{0}", error]);
            }

            return RedirectToAction(nameof(Details), new { id });
        }

        return await SentAsync(authorization, result.SignUrl, result.EmailSent, sendEmail);
    }

    /// <summary>
    /// Revokes an authorization, or withdraws one that waits.
    /// </summary>
    [HttpPost]
    [Admin("payment-authorizations/{id}/revoke", "PaymentAuthorizationsRevoke")]
    [RequestFormLimits(ValueLengthLimit = MaxFormValueLength)]
    public async Task<IActionResult> Revoke(string id, string reason)
    {
        if (!await _authorizationService.AuthorizeAsync(User, PaymentAuthorizationsPermissions.ManagePaymentAuthorizations))
        {
            return Forbid();
        }

        var result = await _authorizations.RevokeAsync(new PaymentAuthorizationRevoke
        {
            AuthorizationId = id,
            UserId = UserId,
            Reason = reason,
        }, HttpContext.RequestAborted);

        if (result.Authorization is null && result.Succeeded is false && await _authorizations.FindAsync(id, HttpContext.RequestAborted) is null)
        {
            return NotFound();
        }

        foreach (var error in result.Errors)
        {
            await _notifier.WarningAsync(H["{0}", error]);
        }

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(!result.Changed
                ? H["The authorization had ended already."]
                : result.Authorization.Status == PaymentAuthorizationStatus.Cancelled
                    ? H["The request has been withdrawn. Its signing link no longer works."]
                    : H["The authorization has been revoked. No new payment is allowed with it."]);
        }

        return RedirectToAction(nameof(Details), new { id });
    }

    /// <summary>
    /// Downloads the signed copy: the text and its certificate of signature, as a PDF.
    /// </summary>
    [Admin("payment-authorizations/{id}/signed-copy", "PaymentAuthorizationsSignedCopy")]
    public async Task<IActionResult> SignedCopy(
        string id,
        [FromServices] ISignatureCertificateService certificates)
    {
        if (!await _authorizationService.AuthorizeAsync(User, PaymentAuthorizationsPermissions.ViewPaymentAuthorizations))
        {
            return Forbid();
        }

        var authorization = await _authorizations.FindAsync(id, HttpContext.RequestAborted);
        var signature = authorization is null ? null : await _signatures.FindAsync(authorization.SignatureRequestId, HttpContext.RequestAborted);

        if (signature?.Evidence is null)
        {
            return NotFound();
        }

        var certificate = await certificates.GetAsync(signature, HttpContext.RequestAborted);

        if (certificate is null)
        {
            await _notifier.WarningAsync(H["There is no signed copy to download."]);

            return RedirectToAction(nameof(Details), new { id });
        }

        return File(certificate.Content, "application/pdf", certificate.FileName);
    }

    // The link is shown once, on this page, when it was not e-mailed: it can't be read back later.
    private async Task<IActionResult> SentAsync(PaymentAuthorization authorization, string signUrl, bool emailSent, bool emailWanted)
    {
        if (emailSent)
        {
            await _notifier.SuccessAsync(H["The signing link was sent to {0}.", authorization.SignerEmail]);

            return RedirectToAction(nameof(Details), new { id = authorization.ItemId });
        }

        try
        {
            // Whoever sees the link can sign, so the authorization says who saw it, before they do.
            await _authorizations.RecordLinkShownAsync(authorization.ItemId, UserId, HttpContext.RequestAborted);
        }
        catch (Exception exception) when (!exception.IsFatal() && !HttpContext.RequestAborted.IsCancellationRequested)
        {
            // Also when another server changed the authorization at the same moment.
            _logger.LogWarning(exception, "The signing link of the payment authorization '{AuthorizationId}' could not be written down as shown, so it was not shown.", authorization.ItemId.SanitizeLogValue());
            await _notifier.WarningAsync(H["The signing link can't be shown right now. Make a new link in a moment."]);

            return RedirectToAction(nameof(Details), new { id = authorization.ItemId });
        }

        Response.Headers.CacheControl = "no-store";

        return View("Sent", new PaymentAuthorizationSentViewModel
        {
            Authorization = authorization,
            SignUrl = signUrl,
            EmailFailed = emailWanted,
        });
    }

    private async Task<IReadOnlyList<(string Name, DateTime ShownUtc)>> GetLinkViewsAsync(PaymentAuthorization authorization)
    {
        var views = new List<(string Name, DateTime ShownUtc)>();

        foreach (var view in authorization.LinkViews ?? [])
        {
            views.Add((await GetUserNameAsync(view.UserId) ?? S["a user who was removed"].Value, view.ShownUtc));
        }

        return views;
    }

    private async Task<RecordRef> ReadSourceAsync(RequestPaymentAuthorizationViewModel model)
    {
        if (model.SourceScope == PaymentAuthorizationSourceScope.Any)
        {
            return default;
        }

        // Only the kinds this user may search, so the form can't be used to read the name of a record they may not see.
        var kind = string.IsNullOrEmpty(model.SourceKind)
            ? null
            : (await _records.GetSearchableSourcesAsync(User, HttpContext.RequestAborted)).FirstOrDefault(source => string.Equals(source.Kind, model.SourceKind, StringComparison.Ordinal));

        if (kind is null || !Enum.IsDefined(model.SourceScope))
        {
            ModelState.AddModelError(nameof(model.SourceKind), S["Choose what kind of record the payments are for."]);

            return default;
        }

        if (model.SourceScope == PaymentAuthorizationSourceScope.Kind)
        {
            return default;
        }

        if (model.Records is null
            || !model.Records.TryGetValue(kind.Kind, out var value)
            || !RecordRef.TryParse(value, out var record)
            || !string.Equals(record.Kind, kind.Kind, StringComparison.Ordinal)
            || await _records.GetSummaryAsync(record, HttpContext.RequestAborted) is null)
        {
            ModelState.AddModelError(nameof(model.SourceKind), S["Choose the record the payments are for."]);

            return default;
        }

        return record;
    }

    // A signer who may pay for the payer and has an account signs as that account, and finds the request on their page.
    private async Task<string> FindSignerUserIdAsync(PartyRef payer, string email)
    {
        if (string.IsNullOrEmpty(email)
            || HttpContext.RequestServices.GetService<UserManager<IUser>>() is not { } userManager
            || HttpContext.RequestServices.GetService<IPartyMembershipService>() is not { } membership)
        {
            return null;
        }

        foreach (var userId in (await membership.GetMemberUserIdsAsync(payer, PartyAccess.Billing, HttpContext.RequestAborted)).Take(MaxMembersRead))
        {
            if (await userManager.FindByIdAsync(userId) is { } user
                && string.Equals(await userManager.GetEmailAsync(user), email, StringComparison.OrdinalIgnoreCase))
            {
                return userId;
            }
        }

        return null;
    }

    private async Task<string> GetUserNameAsync(string userId)
    {
        if (string.IsNullOrEmpty(userId)
            || HttpContext.RequestServices.GetService<UserManager<IUser>>() is not { } userManager
            || await userManager.FindByIdAsync(userId) is not { } user)
        {
            return null;
        }

        return HttpContext.RequestServices.GetService<IDisplayNameProvider>() is { } displayNames
            ? await displayNames.GetAsync(user, HttpContext.RequestAborted)
            : user.UserName;
    }

    private static RouteValueDictionary ToRouteValues(PaymentAuthorizationsListOptions options)
        => new()
        {
            { "Options.Search", string.IsNullOrWhiteSpace(options.Search) ? null : options.Search },
            { "Options.Status", options.Status },
            { "Options.Rail", string.IsNullOrEmpty(options.Rail) ? null : options.Rail },
            { "Options.Payer", string.IsNullOrEmpty(options.Payer) ? null : options.Payer },
        };
}
