using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Learning.Xapi.Core;
using CrestApps.OrchardCore.Learning.Xapi.Services;
using CrestApps.OrchardCore.Learning.Xapi.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Learning.Xapi.Controllers;

/// <summary>
/// The statements of the Learning Record Store in the admin: a list with filters by actor, verb, activity,
/// registration and date, and the page of one statement. Both need Read all learning statements.
/// </summary>
[Admin]
public sealed class StatementsAdminController : Controller
{
    private static readonly (string Id, string Label)[] _commonVerbs =
    [
        ("http://adlnet.gov/expapi/verbs/answered", "answered"),
        ("http://adlnet.gov/expapi/verbs/attempted", "attempted"),
        ("http://adlnet.gov/expapi/verbs/completed", "completed"),
        ("http://adlnet.gov/expapi/verbs/experienced", "experienced"),
        ("http://adlnet.gov/expapi/verbs/failed", "failed"),
        ("http://adlnet.gov/expapi/verbs/initialized", "initialized"),
        ("http://adlnet.gov/expapi/verbs/launched", "launched"),
        ("http://adlnet.gov/expapi/verbs/passed", "passed"),
        ("http://adlnet.gov/expapi/verbs/progressed", "progressed"),
        ("http://adlnet.gov/expapi/verbs/terminated", "terminated"),
        ("http://adlnet.gov/expapi/verbs/voided", "voided"),
        ("https://w3id.org/xapi/adl/verbs/abandoned", "abandoned"),
        ("https://w3id.org/xapi/adl/verbs/satisfied", "satisfied"),
        ("https://w3id.org/xapi/adl/verbs/waived", "waived"),
    ];

    private readonly XapiStatementBrowser _browser;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="StatementsAdminController"/> class.
    /// </summary>
    public StatementsAdminController(
        XapiStatementBrowser browser,
        IAuthorizationService authorizationService,
        IStringLocalizer<StatementsAdminController> stringLocalizer)
    {
        _browser = browser;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the statements, newest first.
    /// </summary>
    /// <param name="options">The filters.</param>
    /// <param name="pagerParameters">The pager parameters.</param>
    /// <param name="pagerOptions">The pager options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    /// <returns>The list.</returns>
    [HttpGet]
    [Admin("learning/statements", "LearningStatements")]
    public async Task<IActionResult> Index(StatementListOptions options, PagerParameters pagerParameters, [FromServices] IOptions<PagerOptions> pagerOptions, [FromServices] IShapeFactory shapeFactory)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningXapiPermissions.ReadAllLearningStatements))
        {
            return Forbid();
        }

        options ??= new StatementListOptions();

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (count, rows, filter) = await _browser.PageAsync(options, (pager.Page - 1) * pager.PageSize, pager.PageSize, HttpContext.RequestAborted);

        var route = new RouteValueDictionary
        {
            ["Options.Actor"] = options.Actor,
            ["Options.Verb"] = options.Verb,
            ["Options.Activity"] = options.Activity,
            ["Options.Registration"] = options.Registration,
            ["Options.From"] = options.From,
            ["Options.To"] = options.To,
        };

        var model = new StatementListViewModel
        {
            Options = options,
            Verbs = _commonVerbs
                .Select(verb => new SelectListItem(verb.Label, verb.Id, string.Equals(verb.Id, filter.Verb, StringComparison.Ordinal)))
                .ToList(),
        };

        if (!string.IsNullOrEmpty(filter.Verb) && !_commonVerbs.Any(verb => verb.Id == filter.Verb))
        {
            model.Verbs.Add(new SelectListItem(filter.Verb, filter.Verb, selected: true));
        }

        model.List = new AdminListContext<XapiStatementRow>
        {
            Source = rows.ToList(),
            Pager = await shapeFactory.PagerAsync(pager, count, route),
            ToolbarActions = await shapeFactory.CreateAsync("LearningStatementListFilters", Arguments.From(new { ListModel = model })),
        };

        return View(model);
    }

    /// <summary>
    /// Shows a statement.
    /// </summary>
    /// <param name="id">The statement id.</param>
    /// <returns>The page.</returns>
    [HttpGet]
    [Admin("learning/statements/{id}", "LearningStatement")]
    public async Task<IActionResult> Display(string id)
    {
        if (!await _authorizationService.AuthorizeAsync(User, LearningXapiPermissions.ReadAllLearningStatements))
        {
            return Forbid();
        }

        var row = await _browser.FindAsync(id, HttpContext.RequestAborted);

        if (row is null)
        {
            return NotFound();
        }

        var statement = JsonNode.Parse(row.Record.Statement).AsObject();

        return View(new StatementDetailViewModel
        {
            Record = row.Record,
            Summary = row.Summary,
            Actor = row.Actor,
            Timestamp = XapiAgents.Text(statement["timestamp"]),
            Json = statement.ToJsonString(new JsonSerializerOptions { WriteIndented = true }),
        });
    }
}
