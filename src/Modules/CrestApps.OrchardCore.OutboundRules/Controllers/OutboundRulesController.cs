using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.ViewModels;
using Microsoft.AspNetCore.Authorization;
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
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Navigation;
using OrchardCore.Routing;

namespace CrestApps.OrchardCore.OutboundRules.Controllers;

/// <summary>
/// Shows the rules that count for calls and texts, with their sources, and lets an administrator state that a lawyer
/// reviewed them. Nothing here changes a rule.
/// </summary>
[Admin]
public sealed class OutboundRulesController : Controller
{
    private const int MaximumNameLength = 200;

    private readonly OutboundRuleCatalog _catalog;
    private readonly OutboundRuleNames _names;
    private readonly IAuthorizationService _authorizationService;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRulesController"/> class.
    /// </summary>
    /// <param name="catalog">The rules.</param>
    /// <param name="names">The names of the parts of a rule.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OutboundRulesController(
        OutboundRuleCatalog catalog,
        OutboundRuleNames names,
        IAuthorizationService authorizationService,
        INotifier notifier,
        IHtmlLocalizer<OutboundRulesController> htmlLocalizer,
        IStringLocalizer<OutboundRulesController> stringLocalizer)
    {
        _catalog = catalog;
        _names = names;
        _authorizationService = authorizationService;
        _notifier = notifier;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the rules.
    /// </summary>
    /// <param name="options">The search and the filters.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    [Admin("outbound-rules", "OutboundRulesIndex")]
    public async Task<IActionResult> Index(
        OutboundRulesListOptions options,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OutboundRulesPermissions.ViewOutboundDecisions))
        {
            return Forbid();
        }

        options ??= new OutboundRulesListOptions();

        var all = await _catalog.GetRulesAsync();
        OutboundRuleEntry[] found = [.. all.Where(entry => IsChosen(entry, options))];
        var pager = new Pager(pagerParameters, pagerOptions.Value);

        return View(new OutboundRulesIndexViewModel
        {
            Options = options,
            CanManage = await _authorizationService.AuthorizeAsync(User, OutboundRulesPermissions.ManageOutboundRules),
            NotReviewed = all.Count(entry => entry.Status == OutboundReviewStatus.Unreviewed),
            Expired = all.Count(entry => entry.Status == OutboundReviewStatus.Expired),
            List = new AdminListContext<OutboundRuleEntry>
            {
                Source = [.. found.Skip(pager.GetStartIndex()).Take(pager.PageSize)],
                Pager = await shapeFactory.PagerAsync(pager, found.Length, ToRouteValues(options)),
                ToolbarActions = await shapeFactory.CreateAsync<OutboundRulesFiltersViewModel>("OutboundRulesFilters", filters =>
                {
                    filters.Places =
                    [
                        new SelectListItem(S["All places"], string.Empty, string.IsNullOrEmpty(options.Place)),
                        .. GetPlaces(all).Select(place => new SelectListItem(place.Name, place.Code, place.Code == options.Place)),
                    ];
                    filters.Families =
                    [
                        new SelectListItem(S["All topics"], string.Empty, string.IsNullOrEmpty(options.Family)),
                        .. OutboundRuleNames.Families
                            .Where(family => all.Any(entry => entry.Definition?.Family == family))
                            .Select(family => new SelectListItem(_names.DescribeFamily(family), family, family == options.Family)),
                    ];
                    filters.Statuses =
                    [
                        new SelectListItem(S["All review states"], string.Empty, options.Status is null),
                        .. Enum.GetValues<OutboundReviewStatus>().Select(status => new SelectListItem(_names.DescribeReview(status), status.ToString(), status == options.Status)),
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
    [Admin("outbound-rules", "OutboundRulesIndex")]
    public async Task<IActionResult> IndexFilterPost(OutboundRulesIndexViewModel model)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OutboundRulesPermissions.ViewOutboundDecisions))
        {
            return Forbid();
        }

        return RedirectToAction(nameof(Index), ToRouteValues(model.Options ?? new OutboundRulesListOptions()));
    }

    /// <summary>
    /// Shows a rule.
    /// </summary>
    /// <param name="id">The rule's id.</param>
    [Admin("outbound-rules/rule/{id}", "OutboundRulesDetails")]
    public async Task<IActionResult> Details(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OutboundRulesPermissions.ViewOutboundDecisions))
        {
            return Forbid();
        }

        if (await _catalog.FindAsync(id) is not { } entry)
        {
            return NotFound();
        }

        return View(new OutboundRuleDetailsViewModel
        {
            Entry = entry,
            CanManage = await _authorizationService.AuthorizeAsync(User, OutboundRulesPermissions.ManageOutboundRules),
        });
    }

    /// <summary>
    /// Shows every rule of a place on one page, for the lawyer who reviews them.
    /// </summary>
    /// <param name="place">The place's code.</param>
    [Admin("outbound-rules/sheet/{place}", "OutboundRulesSheet")]
    public async Task<IActionResult> Sheet(string place)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OutboundRulesPermissions.ViewOutboundDecisions))
        {
            return Forbid();
        }

        OutboundRuleEntry[] entries = [.. (await _catalog.GetRulesAsync()).Where(entry => string.Equals(entry.Place.Code, place, StringComparison.OrdinalIgnoreCase))];

        return entries.Length == 0
            ? NotFound()
            : View(new OutboundRuleSheetViewModel
            {
                PlaceName = entries[0].Place.Name,
                PlaceCode = entries[0].Place.Code,
                Entries = entries,
            });
    }

    /// <summary>
    /// Shows the form that states a review.
    /// </summary>
    /// <param name="displayManager">The display manager.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="reviews">The reviews.</param>
    /// <param name="place">The place it starts with.</param>
    [Admin("outbound-rules/review", "OutboundRulesReview")]
    public async Task<IActionResult> Review(
        [FromServices] IDisplayManager<OutboundReviewViewModel> displayManager,
        [FromServices] IUpdateModelAccessor updateModelAccessor,
        [FromServices] OutboundRuleReviews reviews,
        string place = null)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OutboundRulesPermissions.ManageOutboundRules))
        {
            return Forbid();
        }

        var model = new OutboundReviewViewModel
        {
            Places = string.IsNullOrEmpty(place) ? [] : [place],
        };

        await PopulateAsync(model, reviews);

        // A year is how long the rules the platform ships are trusted at most.
        model.ReviewDue = DateOnly.FromDateTime(model.FirstDue.ToDateTime(TimeOnly.MinValue).AddYears(1));
        model.Editor = await displayManager.BuildEditorAsync(model, updateModelAccessor.ModelUpdater, isNew: true);

        return View(model);
    }

    /// <summary>
    /// States a review.
    /// </summary>
    /// <param name="displayManager">The display manager.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="reviews">The reviews.</param>
    [HttpPost]
    [ActionName(nameof(Review))]
    [Admin("outbound-rules/review", "OutboundRulesReview")]
    public async Task<IActionResult> ReviewPost(
        [FromServices] IDisplayManager<OutboundReviewViewModel> displayManager,
        [FromServices] IUpdateModelAccessor updateModelAccessor,
        [FromServices] OutboundRuleReviews reviews)
    {
        if (!await _authorizationService.AuthorizeAsync(User, OutboundRulesPermissions.ManageOutboundRules))
        {
            return Forbid();
        }

        var model = new OutboundReviewViewModel();
        await PopulateAsync(model, reviews);
        model.Editor = await displayManager.UpdateEditorAsync(model, updateModelAccessor.ModelUpdater, isNew: true);

        Validate(model);

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var count = await reviews.ConfirmAsync(User, new OutboundReviewStatement
        {
            Places = model.Places,
            Reviewer = model.Reviewer,
            Reference = model.Reference,
            ReviewDue = model.ReviewDue.Value,
        });

        if (count == 0)
        {
            ModelState.AddModelError(nameof(model.Places), S["Nothing was written down, because none of these places has rules to review."]);

            return View(model);
        }

        await _notifier.SuccessAsync(H.Plural(count, "The review of 1 rule has been written down.", "The review of {0} rules has been written down."));

        return RedirectToAction(nameof(Index));
    }

    private async Task PopulateAsync(OutboundReviewViewModel model, OutboundRuleReviews reviews)
    {
        var all = await _catalog.GetRulesAsync();

        model.PlaceOptions = [.. GetPlaces(all).Select(place =>
        {
            var open = all.Count(entry => entry.Place.Code == place.Code && entry.Status != OutboundReviewStatus.Reviewed);

            return new SelectListItem(open == 0 ? S["{0} (reviewed)", place.Name] : S["{0} ({1} to review)", place.Name, open], place.Code);
        })];
        (model.FirstDue, model.LastDue) = reviews.GetDueRange();
    }

    private void Validate(OutboundReviewViewModel model)
    {
        if (model.Places.Length == 0)
        {
            ModelState.AddModelError(nameof(model.Places), S["Choose the places whose rules were reviewed."]);
        }

        if (string.IsNullOrWhiteSpace(model.Reviewer) || model.Reviewer.Length > MaximumNameLength)
        {
            ModelState.AddModelError(nameof(model.Reviewer), S["Enter the name of the lawyer, in at most {0} characters.", MaximumNameLength]);
        }

        if (string.IsNullOrWhiteSpace(model.Reference) || model.Reference.Length > MaximumNameLength)
        {
            ModelState.AddModelError(nameof(model.Reference), S["Enter where the review is kept, in at most {0} characters.", MaximumNameLength]);
        }

        if (model.ReviewDue is not DateOnly due || due < model.FirstDue || due > model.LastDue)
        {
            ModelState.AddModelError(nameof(model.ReviewDue), S["Choose a day from {0} to {1}.", model.FirstDue.ToString("d"), model.LastDue.ToString("d")]);
        }

        if (!model.IsStated)
        {
            ModelState.AddModelError(nameof(model.IsStated), S["Confirm that the rules were reviewed."]);
        }
    }

    private bool IsChosen(OutboundRuleEntry entry, OutboundRulesListOptions options)
    {
        if (!string.IsNullOrEmpty(options.Place) && !string.Equals(entry.Place.Code, options.Place, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(options.Family) && !string.Equals(entry.Definition?.Family, options.Family, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (options.Status is { } status && entry.Status != status)
        {
            return false;
        }

        var search = options.Search?.Trim();

        return string.IsNullOrEmpty(search) ||
            Has(entry.Id) ||
            Has(entry.Place.Name) ||
            Has(entry.Definition?.Statement) ||
            Has(entry.Definition is null ? null : _names.DescribeFamily(entry.Definition.Family)) ||
            entry.Sources.Any(source => Has(source.Instrument) || Has(source.Section));

        bool Has(string text)
            => text?.Contains(search, StringComparison.CurrentCultureIgnoreCase) == true;
    }

    private static IEnumerable<OutboundJurisdiction> GetPlaces(IEnumerable<OutboundRuleEntry> entries)
        => entries.Select(entry => entry.Place).DistinctBy(place => place.Code);

    private static RouteValueDictionary ToRouteValues(OutboundRulesListOptions options)
    {
        var values = new RouteValueDictionary();

        Add(nameof(options.Search), options.Search?.Trim());
        Add(nameof(options.Place), options.Place);
        Add(nameof(options.Family), options.Family);
        Add(nameof(options.Status), options.Status?.ToString());

        return values;

        void Add(string name, string value)
        {
            if (!string.IsNullOrEmpty(value))
            {
                values[$"Options.{name}"] = value;
            }
        }
    }
}
