using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.OutboundRules.ViewModels;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Routing;

namespace CrestApps.OrchardCore.OutboundRules.Controllers;

/// <summary>
/// Lists what the rules decided about each call and text, and shows one decision with its evidence.
/// </summary>
[Admin]
public sealed class OutboundDecisionsController : Controller
{
    private readonly IOutboundDecisionStore _decisions;
    private readonly IOutboundDecisionDescriber _describer;
    private readonly OutboundRuleNames _names;
    private readonly OutboundFactTexts _factTexts;
    private readonly IPhoneNumberService _phoneNumbers;
    private readonly IAuthorizationService _authorizationService;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundDecisionsController"/> class.
    /// </summary>
    /// <param name="decisions">The decisions.</param>
    /// <param name="describer">Says in words why a contact was refused.</param>
    /// <param name="names">The names of the parts of a decision.</param>
    /// <param name="factTexts">Says in words what was known.</param>
    /// <param name="phoneNumbers">The phone number service.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="localClock">The clock in the user's time zone.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OutboundDecisionsController(
        IOutboundDecisionStore decisions,
        IOutboundDecisionDescriber describer,
        OutboundRuleNames names,
        OutboundFactTexts factTexts,
        IPhoneNumberService phoneNumbers,
        IAuthorizationService authorizationService,
        ILocalClock localClock,
        IStringLocalizer<OutboundDecisionsController> stringLocalizer)
    {
        _decisions = decisions;
        _describer = describer;
        _names = names;
        _factTexts = factTexts;
        _phoneNumbers = phoneNumbers;
        _authorizationService = authorizationService;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the decisions.
    /// </summary>
    /// <param name="options">The search and the filters.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="sourceOptions">The registered sources.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    [Admin("outbound-decisions", "OutboundDecisionsIndex")]
    public async Task<IActionResult> Index(
        OutboundDecisionsListOptions options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IOptions<OutboundSourceOptions> sourceOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OutboundRulesPermissions.ViewOutboundDecisions))
        {
            return Forbid();
        }

        options ??= new OutboundDecisionsListOptions();

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var number = string.IsNullOrWhiteSpace(options.Search) ? null : PhoneNumberNormalization.ToE164OrTrimmed(options.Search, _phoneNumbers, OutboundRulesConstants.DefaultCountry);
        var isInvalid = number is not null && !PhoneNumber.IsE164(number);
        var page = isInvalid
            ? new OutboundDecisionPage(0, [])
            : await _decisions.PageAsync(new OutboundDecisionQuery
            {
                Destination = number,
                Outcome = options.Kind switch
                {
                    OutboundDecisionKind.Allowed => OutboundOutcome.Allowed,
                    OutboundDecisionKind.Later => OutboundOutcome.NotBefore,
                    OutboundDecisionKind.Refused => OutboundOutcome.Refused,
                    _ => null,
                },
                OnlyOverridden = options.Kind == OutboundDecisionKind.Overridden,
                OnlyMissedObligations = options.Kind == OutboundDecisionKind.MissedObligation,
                SourceKey = options.Source,
                FromUtc = await GetStartAsync(options.Period),
                Skip = pager.GetStartIndex(),
                Take = pager.PageSize,
            }, HttpContext.RequestAborted);

        return View(new OutboundDecisionsIndexViewModel
        {
            Options = options,
            IsSearchInvalid = isInvalid,
            List = new AdminListContext<OutboundDecisionRecord>
            {
                Source = page.Decisions,
                Pager = await shapeFactory.PagerAsync(pager, page.Count, ToRouteValues(options)),
                ToolbarActions = await shapeFactory.CreateAsync<OutboundDecisionsFiltersViewModel>("OutboundDecisionsFilters", filters =>
                {
                    filters.Kinds =
                    [
                        Kind(OutboundDecisionKind.All, S["All decisions"]),
                        Kind(OutboundDecisionKind.Allowed, S["Allowed"]),
                        Kind(OutboundDecisionKind.Later, S["Later"]),
                        Kind(OutboundDecisionKind.Refused, S["Refused"]),
                        Kind(OutboundDecisionKind.Overridden, S["Refused, but made anyway"]),
                        Kind(OutboundDecisionKind.MissedObligation, S["Missed a duty"]),
                    ];
                    filters.Sources =
                    [
                        new SelectListItem(S["All ways of contact"], string.Empty, string.IsNullOrEmpty(options.Source)),
                        .. sourceOptions.Value.Sources.Keys
                            .Where(key => key is not OutboundNumberCheck.CallSourceKey and not OutboundNumberCheck.TextSourceKey)
                            .Select(key => new SelectListItem(_names.DescribeSource(key), key, key == options.Source))
                            .OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase),
                    ];
                    filters.Periods =
                    [
                        Period(OutboundDecisionPeriod.All, S["Any time"]),
                        Period(OutboundDecisionPeriod.Today, S["Today"]),
                        Period(OutboundDecisionPeriod.Week, S["Last 7 days"]),
                        Period(OutboundDecisionPeriod.Month, S["Last 30 days"]),
                    ];
                }),
            },
        });

        SelectListItem Kind(OutboundDecisionKind kind, string text)
            => new(text, kind.ToString(), kind == options.Kind);

        SelectListItem Period(OutboundDecisionPeriod period, string text)
            => new(text, period.ToString(), period == options.Period);
    }

    /// <summary>
    /// Applies the search and the filters.
    /// </summary>
    /// <param name="model">The posted list.</param>
    [HttpPost]
    [ActionName(nameof(Index))]
    [FormValueRequired("submit.Filter")]
    [Admin("outbound-decisions", "OutboundDecisionsIndex")]
    public async Task<IActionResult> IndexFilterPost(OutboundDecisionsIndexViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OutboundRulesPermissions.ViewOutboundDecisions))
        {
            return Forbid();
        }

        return RedirectToAction(nameof(Index), ToRouteValues(model.Options ?? new OutboundDecisionsListOptions()));
    }

    /// <summary>
    /// Shows a decision.
    /// </summary>
    /// <param name="id">The decision's id.</param>
    [Admin("outbound-decisions/{id}", "OutboundDecisionsDetails")]
    public async Task<IActionResult> Details(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OutboundRulesPermissions.ViewOutboundDecisions))
        {
            return Forbid();
        }

        if (await _decisions.FindByIdAsync(id, HttpContext.RequestAborted) is not { } record)
        {
            return NotFound();
        }

        var decision = record.ToDecision();

        return View(new OutboundDecisionDetailsViewModel
        {
            Record = record,
            Reason = await _describer.DescribeAsync(decision, HttpContext.RequestAborted),
            TimeZoneIds = OutboundContactTimes.GetTimeZoneIds(record.Facts),
            Results = new OutboundDecisionResultsViewModel
            {
                Decision = decision,
                Facts = await _factTexts.DescribeAsync(record.Facts),
            },
        });
    }

    private async Task<DateTime?> GetStartAsync(OutboundDecisionPeriod period)
    {
        var days = period switch
        {
            OutboundDecisionPeriod.Today => 0,
            OutboundDecisionPeriod.Week => 6,
            OutboundDecisionPeriod.Month => 29,
            _ => -1,
        };

        return days < 0
            ? null
            : await _localClock.ToUtcLenientAsync((await _localClock.GetLocalNowAsync()).Date.AddDays(-days));
    }

    private static RouteValueDictionary ToRouteValues(OutboundDecisionsListOptions options)
    {
        var values = new RouteValueDictionary();

        if (!string.IsNullOrWhiteSpace(options.Search))
        {
            values["Options.Search"] = options.Search.Trim();
        }

        if (options.Kind != OutboundDecisionKind.All)
        {
            values["Options.Kind"] = options.Kind;
        }

        if (!string.IsNullOrEmpty(options.Source))
        {
            values["Options.Source"] = options.Source;
        }

        if (options.Period != OutboundDecisionPeriod.All)
        {
            values["Options.Period"] = options.Period;
        }

        return values;
    }
}
