using System.Security.Claims;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.Consent.Services;
using CrestApps.OrchardCore.Consent.ViewModels;
using CrestApps.OrchardCore.PhoneNumbers;
using CrestApps.OrchardCore.Users;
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
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Consent.Controllers;

/// <summary>
/// Lists the consents people gave, shows one with its evidence, and records and withdraws them. A recorded consent is
/// never edited.
/// </summary>
[Admin]
[Feature(ConsentConstants.Features.Grants)]
public sealed class ConsentGrantsController : Controller
{
    private readonly IConsentGrantService _grants;
    private readonly IConsentService _consent;
    private readonly ConsentGrantDescriptions _descriptions;
    private readonly IPhoneNumberService _phoneNumbers;
    private readonly IAuthorizationService _authorizationService;
    private readonly ILocalClock _localClock;
    private readonly IClock _clock;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConsentGrantsController"/> class.
    /// </summary>
    /// <param name="grants">The consent records.</param>
    /// <param name="consent">The consent service, which knows the stops.</param>
    /// <param name="descriptions">The names of the parts of a consent.</param>
    /// <param name="phoneNumbers">The phone number service.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="localClock">The clock in the user's time zone.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ConsentGrantsController(
        IConsentGrantService grants,
        IConsentService consent,
        ConsentGrantDescriptions descriptions,
        IPhoneNumberService phoneNumbers,
        IAuthorizationService authorizationService,
        ILocalClock localClock,
        IClock clock,
        INotifier notifier,
        IHtmlLocalizer<ConsentGrantsController> htmlLocalizer,
        IStringLocalizer<ConsentGrantsController> stringLocalizer)
    {
        _grants = grants;
        _consent = consent;
        _descriptions = descriptions;
        _phoneNumbers = phoneNumbers;
        _authorizationService = authorizationService;
        _localClock = localClock;
        _clock = clock;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the consents.
    /// </summary>
    /// <param name="options">The search and the filters.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    [Admin("consents", "ConsentGrantsIndex")]
    public async Task<IActionResult> Index(
        ConsentGrantsListOptions options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ConsentPermissions.ViewConsentGrants))
        {
            return Forbid();
        }

        options ??= new ConsentGrantsListOptions();

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var page = await _grants.PageAsync(new ConsentGrantQuery
        {
            Address = ReadAddress(options.Search),
            Channel = options.Channel,
            State = options.State,
            Skip = pager.GetStartIndex(),
            Take = pager.PageSize,
        }, HttpContext.RequestAborted);

        var routeData = new RouteData();

        foreach (var (key, value) in ToRouteValues(options))
        {
            if (value is not null)
            {
                routeData.Values.TryAdd(key, value);
            }
        }

        return View(new ConsentGrantsIndexViewModel
        {
            Options = options,
            CanManage = await _authorizationService.AuthorizeAsync(User, ConsentPermissions.ManageConsentGrants),
            List = new AdminListContext<ConsentGrant>
            {
                Source = page.Grants,
                Pager = await shapeFactory.PagerAsync(pager, page.Count, routeData),
                ToolbarActions = await shapeFactory.CreateAsync<ConsentGrantsFiltersViewModel>("ConsentGrantsFilters", filters =>
                {
                    filters.Channels =
                    [
                        new SelectListItem(S["Calls, texts and e-mails"], string.Empty, string.IsNullOrEmpty(options.Channel)),
                        .. ConsentChannels.All.Select(channel => new SelectListItem(_descriptions.DescribeChannel(channel), channel, string.Equals(channel, options.Channel, StringComparison.Ordinal))),
                    ];
                    filters.States =
                    [
                        new SelectListItem(S["All states"], string.Empty, options.State is null),
                        new SelectListItem(S["In force"], nameof(ConsentGrantState.Active), options.State == ConsentGrantState.Active),
                        new SelectListItem(S["Ended"], nameof(ConsentGrantState.Ended), options.State == ConsentGrantState.Ended),
                        new SelectListItem(S["Withdrawn"], nameof(ConsentGrantState.Revoked), options.State == ConsentGrantState.Revoked),
                    ];
                }),
            },
        });
    }

    /// <summary>
    /// Applies the search and the filters.
    /// </summary>
    /// <param name="model">The posted list.</param>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("consents", "ConsentGrantsIndex")]
    public async Task<IActionResult> IndexFilterPost(ConsentGrantsIndexViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ConsentPermissions.ViewConsentGrants))
        {
            return Forbid();
        }

        return RedirectToAction(nameof(Index), ToRouteValues(model.Options ?? new ConsentGrantsListOptions()));
    }

    /// <summary>
    /// Shows the form that records a consent.
    /// </summary>
    /// <param name="displayManager">The display manager.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="address">The address it starts with.</param>
    /// <param name="contactKind">The kind of the record the person is.</param>
    /// <param name="contactId">The id of the record the person is.</param>
    /// <param name="returnUrl">The page to go back to.</param>
    [Admin("consents/create", "ConsentGrantsCreate")]
    public async Task<IActionResult> Create(
        [FromServices] IDisplayManager<ConsentGrantEditViewModel> displayManager,
        [FromServices] IUpdateModelAccessor updateModelAccessor,
        string address = null,
        string contactKind = null,
        string contactId = null,
        string returnUrl = null)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ConsentPermissions.ManageConsentGrants))
        {
            return Forbid();
        }

        var model = new ConsentGrantEditViewModel
        {
            Address = address,
            Channel = address?.Contains('@', StringComparison.Ordinal) == true ? ConsentChannels.Email : ConsentChannels.Phone,
            ContactKind = contactKind,
            ContactId = contactId,
            ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null,
        };
        model.Editor = await displayManager.BuildEditorAsync(model, updateModelAccessor.ModelUpdater, isNew: true);

        return View(model);
    }

    /// <summary>
    /// Records a consent.
    /// </summary>
    /// <param name="displayManager">The display manager.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("consents/create", "ConsentGrantsCreate")]
    public async Task<IActionResult> CreatePost(
        [FromServices] IDisplayManager<ConsentGrantEditViewModel> displayManager,
        [FromServices] IUpdateModelAccessor updateModelAccessor)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ConsentPermissions.ManageConsentGrants))
        {
            return Forbid();
        }

        var model = new ConsentGrantEditViewModel();
        model.Editor = await displayManager.UpdateEditorAsync(model, updateModelAccessor.ModelUpdater, isNew: true);
        model.ReturnUrl = Url.IsLocalUrl(model.ReturnUrl) ? model.ReturnUrl : null;

        if (!ModelState.IsValid)
        {
            return View(nameof(Create), model);
        }

        var result = await _grants.RecordAsync(new ConsentGrantRequest
        {
            Channel = model.Channel,
            Address = ReadAddress(model.Address),
            ContactKind = model.ContactKind,
            ContactId = model.ContactId,
            Kind = model.Kind,
            Basis = model.Basis,
            Purposes = model.Purposes,
            Technologies = model.Technologies,
            Seller = model.Seller,
            Method = model.Method,
            Wording = model.Wording,
            Form = model.Form,
            EvidenceLocation = model.EvidenceLocation,
            GivenUtc = await ReadAsync(model.Given),
            EndsUtc = await ReadAsync(model.Ends),
            UserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            Source = ConsentGrantSources.Admin,
        }, HttpContext.RequestAborted);

        if (!result.Succeeded)
        {
            foreach (var problem in result.Problems)
            {
                ModelState.AddModelError(GetField(problem), _descriptions.DescribeProblem(problem));
            }

            return View(nameof(Create), model);
        }

        await _notifier.SuccessAsync(result.IsNew ? H["The consent has been recorded."] : H["This consent was on record already."]);
        await WarnAboutStopAsync(result.Grant);

        return model.ReturnUrl is null
            ? RedirectToAction(nameof(Details), new { id = result.Grant.ItemId })
            : LocalRedirect(model.ReturnUrl);
    }

    /// <summary>
    /// Shows a consent with its evidence.
    /// </summary>
    /// <param name="id">The consent's id.</param>
    /// <param name="addresses">The protector of network addresses.</param>
    /// <param name="returnUrl">The page to go back to.</param>
    [Admin("consents/{id}", "ConsentGrantsDetails")]
    public async Task<IActionResult> Details(
        string id,
        [FromServices] IRemoteAddressProtector addresses,
        string returnUrl = null)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ConsentPermissions.ViewConsentGrants))
        {
            return Forbid();
        }

        var grant = await _grants.GetAsync(id, HttpContext.RequestAborted);

        if (grant is null)
        {
            return NotFound();
        }

        return View(new ConsentGrantDetailsViewModel
        {
            Grant = grant,
            State = grant.GetState(_clock.UtcNow),
            IsIntact = ConsentWording.IsIntact(grant),
            NetworkAddress = grant.Evidence?.SignUpAddress is { } stored ? addresses.Reveal(DefaultConsentGrantService.AddressPurpose, stored) : null,
            AddedByName = await GetUserNameAsync(grant.Evidence?.AddedByUserId),
            RevokedByName = await GetUserNameAsync(grant.RevokedByUserId),
            CanRevoke = grant.RevokedUtc is null && await _authorizationService.AuthorizeAsync(User, ConsentPermissions.ManageConsentGrants),
            ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null,
        });
    }

    /// <summary>
    /// Withdraws a consent.
    /// </summary>
    /// <param name="id">The consent's id.</param>
    /// <param name="reason">Why.</param>
    /// <param name="returnUrl">The page to go back to.</param>
    [HttpPost]
    [Admin("consents/{id}/withdraw", "ConsentGrantsRevoke")]
    public async Task<IActionResult> Revoke(string id, string reason, string returnUrl = null)
    {
        if (!await _authorizationService.AuthorizeAsync(User, ConsentPermissions.ManageConsentGrants))
        {
            return Forbid();
        }

        if (await _grants.GetAsync(id, HttpContext.RequestAborted) is null)
        {
            return NotFound();
        }

        await _grants.RevokeAsync(id, reason, User.FindFirstValue(ClaimTypes.NameIdentifier), HttpContext.RequestAborted);
        await _notifier.SuccessAsync(H["The consent has been withdrawn. Contacts that need it are refused from now on."]);

        return Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction(nameof(Details), new { id });
    }

    // A stop wins over a consent. Who records one for a person who said stop has to know that it changes nothing.
    private async Task WarnAboutStopAsync(ConsentGrant grant)
    {
        foreach (var purpose in grant.Purposes)
        {
            var status = await _consent.GetAsync(new ConsentQuery
            {
                Channel = grant.Channel,
                Address = grant.Address,
                ContactKind = grant.ContactKind,
                ContactId = grant.ContactId,
                Purpose = purpose,
            }, HttpContext.RequestAborted);

            if (status.HasOptedOut)
            {
                await _notifier.WarningAsync(H["This person asked not to be contacted, and that still counts: the consent doesn't undo it."]);

                return;
            }
        }
    }

    private string ReadAddress(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return text.Contains('@', StringComparison.Ordinal)
            ? text.Trim()
            : PhoneNumberNormalization.ToE164OrTrimmed(text, _phoneNumbers);
    }

    private async Task<DateTime?> ReadAsync(DateTime? local)
        => local is null ? null : await _localClock.ToUtcLenientAsync(local.Value);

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

    private static string GetField(ConsentGrantProblem problem)
        => problem switch
        {
            ConsentGrantProblem.Channel => nameof(ConsentGrantEditViewModel.Channel),
            ConsentGrantProblem.Address => nameof(ConsentGrantEditViewModel.Address),
            ConsentGrantProblem.Purpose => nameof(ConsentGrantEditViewModel.Purposes),
            ConsentGrantProblem.Wording => nameof(ConsentGrantEditViewModel.Wording),
            ConsentGrantProblem.Given or ConsentGrantProblem.GivenInTheFuture => nameof(ConsentGrantEditViewModel.Given),
            ConsentGrantProblem.Method => nameof(ConsentGrantEditViewModel.Method),
            ConsentGrantProblem.Basis => nameof(ConsentGrantEditViewModel.Basis),
            _ => nameof(ConsentGrantEditViewModel.Ends),
        };

    private static RouteValueDictionary ToRouteValues(ConsentGrantsListOptions options)
        => new()
        {
            { "Options.Search", string.IsNullOrWhiteSpace(options.Search) ? null : options.Search },
            { "Options.Channel", string.IsNullOrEmpty(options.Channel) ? null : options.Channel },
            { "Options.State", options.State },
        };
}
