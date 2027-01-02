using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.OutboundRules.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.OutboundRules.Controllers;

/// <summary>
/// Makes past decisions again, to see which ones today's rules would decide otherwise.
/// </summary>
[Admin]
public sealed class OutboundAuditsController : Controller
{
    private const int RefreshSeconds = 5;

    private readonly OutboundAudits _audits;
    private readonly IAuthorizationService _authorizationService;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundAuditsController"/> class.
    /// </summary>
    /// <param name="audits">The checks.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="localClock">The user's clock.</param>
    /// <param name="stringLocalizer">The localizer.</param>
    public OutboundAuditsController(
        OutboundAudits audits,
        IAuthorizationService authorizationService,
        ILocalClock localClock,
        IStringLocalizer<OutboundAuditsController> stringLocalizer)
    {
        _audits = audits;
        _authorizationService = authorizationService;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Lists the checks.
    /// </summary>
    /// <param name="pagerParameters">The page.</param>
    /// <param name="pagerOptions">The pager's options.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    [Admin("outbound-rules/past-decisions", "OutboundAuditsIndex")]
    public async Task<IActionResult> Index(
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await CanViewAsync())
        {
            return Forbid();
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var (audits, count) = await _audits.PageAsync(pager.GetStartIndex(), pager.PageSize, HttpContext.RequestAborted);

        return View(new OutboundAuditsIndexViewModel
        {
            List = new AdminListContext<OutboundAudit>
            {
                Source = audits,
                Pager = await shapeFactory.PagerAsync(pager, count, []),
            },
        });
    }

    /// <summary>
    /// Shows the form that starts a check.
    /// </summary>
    /// <param name="displayManager">The display manager.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="sources">The ways of contact.</param>
    /// <param name="names">The names.</param>
    [Admin("outbound-rules/past-decisions/create", "OutboundAuditsCreate")]
    public async Task<IActionResult> Create(
        [FromServices] IDisplayManager<OutboundAuditFormViewModel> displayManager,
        [FromServices] IUpdateModelAccessor updateModelAccessor,
        [FromServices] IOptions<OutboundSourceOptions> sources,
        [FromServices] OutboundRuleNames names)
    {
        if (!await CanViewAsync())
        {
            return Forbid();
        }

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).Date);
        var model = new OutboundAuditFormViewModel
        {
            From = today.AddDays(-29),
            To = today,
            Sources = GetSources(sources.Value, names),
        };

        model.Editor = await displayManager.BuildEditorAsync(model, updateModelAccessor.ModelUpdater, isNew: true);

        return View(model);
    }

    /// <summary>
    /// Starts a check.
    /// </summary>
    /// <param name="displayManager">The display manager.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    /// <param name="sources">The ways of contact.</param>
    /// <param name="names">The names.</param>
    [HttpPost]
    [ActionName(nameof(Create))]
    [Admin("outbound-rules/past-decisions/create", "OutboundAuditsCreate")]
    public async Task<IActionResult> CreatePost(
        [FromServices] IDisplayManager<OutboundAuditFormViewModel> displayManager,
        [FromServices] IUpdateModelAccessor updateModelAccessor,
        [FromServices] IOptions<OutboundSourceOptions> sources,
        [FromServices] OutboundRuleNames names)
    {
        if (!await CanViewAsync())
        {
            return Forbid();
        }

        var model = new OutboundAuditFormViewModel
        {
            Sources = GetSources(sources.Value, names),
        };

        model.Editor = await displayManager.UpdateEditorAsync(model, updateModelAccessor.ModelUpdater, isNew: true);

        if (ModelState.IsValid)
        {
            Validate(model);
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        var audit = new OutboundAudit
        {
            Rules = model.Rules,
            FromUtc = await _localClock.ToUtcLenientAsync(model.From.Value.ToDateTime(TimeOnly.MinValue)),
            ToUtc = await _localClock.ToUtcLenientAsync(model.To.Value.AddDays(1).ToDateTime(TimeOnly.MinValue)),
            SourceKey = string.IsNullOrEmpty(model.Source) ? null : model.Source,
            UserName = User.Identity?.Name,
        };

        await _audits.StartAsync(audit, HttpContext.RequestAborted);

        return RedirectToAction(nameof(Details), new { id = audit.ItemId });
    }

    /// <summary>
    /// Shows what a check found.
    /// </summary>
    /// <param name="id">The identifier of the check.</param>
    /// <param name="pagerParameters">The page of the decisions.</param>
    /// <param name="pagerOptions">The pager's options.</param>
    /// <param name="decisions">The decisions.</param>
    /// <param name="campaignNames">Name the campaigns.</param>
    /// <param name="shapeFactory">The shape factory.</param>
    [Admin("outbound-rules/past-decisions/{id}", "OutboundAuditsDetails")]
    public async Task<IActionResult> Details(
        string id,
        PagerParameters pagerParameters,
        [FromServices] IOptions<PagerOptions> pagerOptions,
        [FromServices] IOutboundDecisionStore decisions,
        [FromServices] IEnumerable<IOutboundCampaignNameSource> campaignNames,
        [FromServices] IShapeFactory shapeFactory)
    {
        if (!await CanViewAsync())
        {
            return Forbid();
        }

        if (await _audits.FindAsync(id, HttpContext.RequestAborted) is not { } audit)
        {
            return NotFound();
        }

        if (audit.State == OutboundCheckState.Running)
        {
            Response.Headers["Refresh"] = RefreshSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        var pager = new Pager(pagerParameters, pagerOptions.Value);
        var entries = new List<OutboundAuditEntry>();

        foreach (var finding in audit.Findings.Skip(pager.GetStartIndex()).Take(pager.PageSize))
        {
            entries.Add(new OutboundAuditEntry
            {
                Finding = finding,
                Decision = await decisions.FindByIdAsync(finding.DecisionId, HttpContext.RequestAborted),
            });
        }

        return View(new OutboundAuditDetailsViewModel
        {
            Audit = audit,
            Campaigns = await FindCampaignsAsync(audit, campaignNames),
            List = new AdminListContext<OutboundAuditEntry>
            {
                Source = entries,
                Pager = await shapeFactory.PagerAsync(pager, audit.Findings.Count, []),
            },
        });
    }

    private async Task<Dictionary<string, string>> FindCampaignsAsync(OutboundAudit audit, IEnumerable<IOutboundCampaignNameSource> sources)
    {
        string[] ids = [.. audit.Groups.Select(group => group.CampaignId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal)];
        var names = new Dictionary<string, string>(StringComparer.Ordinal);

        if (ids.Length == 0)
        {
            return names;
        }

        foreach (var source in sources)
        {
            foreach (var (id, name) in await source.FindAsync(ids, HttpContext.RequestAborted))
            {
                names[id] = name;
            }
        }

        return names;
    }

    private void Validate(OutboundAuditFormViewModel model)
    {
        if (model.From is null)
        {
            ModelState.AddModelError(nameof(model.From), S["Enter the first day."]);
        }

        if (model.To is null)
        {
            ModelState.AddModelError(nameof(model.To), S["Enter the last day."]);
        }
        else if (model.To < model.From)
        {
            ModelState.AddModelError(nameof(model.To), S["The last day can't be before the first day."]);
        }

        if (!Enum.IsDefined(model.Rules))
        {
            ModelState.AddModelError(nameof(model.Rules), S["Choose which rules to check with."]);
        }

        if (!string.IsNullOrEmpty(model.Source) && !model.Sources.Any(source => source.Value == model.Source))
        {
            ModelState.AddModelError(nameof(model.Source), S["This way of contact doesn't exist."]);
        }
    }

    private SelectListItem[] GetSources(OutboundSourceOptions options, OutboundRuleNames names)
        =>
        [
            new SelectListItem(S["All ways of contact"], string.Empty),
            .. options.Sources.Keys
                .Where(key => key is not OutboundNumberCheck.CallSourceKey and not OutboundNumberCheck.TextSourceKey)
                .Select(key => new SelectListItem(names.DescribeSource(key), key))
                .OrderBy(item => item.Text, StringComparer.CurrentCultureIgnoreCase),
        ];

    private Task<bool> CanViewAsync()
        => _authorizationService.AuthorizeAsync(User, OutboundRulesPermissions.ViewOutboundDecisions);
}
