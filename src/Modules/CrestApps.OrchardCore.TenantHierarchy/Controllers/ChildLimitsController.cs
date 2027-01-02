using System.Globalization;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Core.Services;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.TenantHierarchy.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TenantHierarchy.Controllers;

/// <summary>
/// Shows and changes how much a child tenant may use.
/// </summary>
[Admin]
[Feature(TenantHierarchyConstants.Features.Parent)]
public sealed class ChildLimitsController : Controller
{
    private readonly ChildTenantManager _manager;
    private readonly ITenantHierarchyBroker _broker;
    private readonly HierarchyLabelsProvider _labelsProvider;
    private readonly IAuthorizationService _authorizationService;
    private readonly ShellSettings _shellSettings;
    private readonly SiteCalendar _calendar;
    private readonly INotifier _notifier;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChildLimitsController"/> class.
    /// </summary>
    /// <param name="manager">Changes child tenants.</param>
    /// <param name="broker">The tenant hierarchy broker.</param>
    /// <param name="labelsProvider">The words the screens use.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="shellSettings">The settings of the parent.</param>
    /// <param name="calendar">Tells the day in the time zone of this site.</param>
    /// <param name="notifier">The notifier.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    /// <param name="htmlLocalizer">The HTML localizer.</param>
    public ChildLimitsController(
        ChildTenantManager manager,
        ITenantHierarchyBroker broker,
        HierarchyLabelsProvider labelsProvider,
        IAuthorizationService authorizationService,
        ShellSettings shellSettings,
        SiteCalendar calendar,
        INotifier notifier,
        IStringLocalizer<ChildLimitsController> stringLocalizer,
        IHtmlLocalizer<ChildLimitsController> htmlLocalizer)
    {
        _manager = manager;
        _broker = broker;
        _labelsProvider = labelsProvider;
        _authorizationService = authorizationService;
        _shellSettings = shellSettings;
        _calendar = calendar;
        _notifier = notifier;
        S = stringLocalizer;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Shows the limits of a child tenant and what it uses of them.
    /// </summary>
    /// <param name="id">The registry entry identifier.</param>
    [HttpGet]
    [Admin("children/{id}/limits", "TenantHierarchyChildrenLimits")]
    public async Task<IActionResult> Index(string id)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        return await FindAsync(id) is { } info
            ? View(await BuildAsync(info, null))
            : NotFound();
    }

    /// <summary>
    /// Changes the limits.
    /// </summary>
    /// <param name="id">The registry entry identifier.</param>
    /// <param name="model">The limits.</param>
    [HttpPost]
    [ActionName(nameof(Index))]
    [Admin("children/{id}/limits", "TenantHierarchyChildrenLimits")]
    public async Task<IActionResult> IndexPost(string id, ChildLimitsViewModel model)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        if (await FindAsync(id) is not { } info)
        {
            return NotFound();
        }

        var limits = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in model.Rows)
        {
            row.Kind = row.Kind?.Trim();

            if (row.Limit is not { } limit)
            {
                continue;
            }

            if (!ChildTenantPlanRules.IsKind(row.Kind))
            {
                ModelState.AddModelError(string.Empty, string.IsNullOrEmpty(row.Kind)
                    ? S["Enter what the limit of {0} is for, or remove it.", limit.ToString("N0", CultureInfo.CurrentCulture)]
                    : S["'{0}' can't be the name of a limit. Use letters and digits without spaces, such as Staff.", row.Kind]);
            }
            else if (limit < 0)
            {
                ModelState.AddModelError(string.Empty, S["Enter 0 or more for {0}.", row.Kind]);
            }
            else if (!limits.TryAdd(row.Kind, limit))
            {
                ModelState.AddModelError(string.Empty, S["{0} is listed twice.", row.Kind]);
            }
        }

        if (ModelState.IsValid)
        {
            var result = await _manager.SetLimitsAsync(id, limits);

            if (result.Succeeded)
            {
                await _notifier.SuccessAsync(H["The limits of {0} were saved.", info.Entry.DisplayName]);

                return RedirectToAction(nameof(Index), new { id });
            }

            ModelState.AddModelError(string.Empty, result.Error);
        }

        return View(await BuildAsync(info, model.Rows));
    }

    /// <summary>
    /// Shows the form that raises a limit for a while.
    /// </summary>
    /// <param name="id">The registry entry identifier.</param>
    /// <param name="kind">The kind of limit to start with.</param>
    [HttpGet]
    [Admin("children/{id}/limits/raise", "TenantHierarchyChildrenRaiseLimit")]
    public async Task<IActionResult> Raise(string id, string kind)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        return await FindAsync(id) is { Entry.Plan.Limits.Count: > 0 } info
            ? View(await PopulateAsync(info, new RaiseLimitViewModel { Kind = kind }))
            : NotFound();
    }

    /// <summary>
    /// Raises a limit for a while.
    /// </summary>
    /// <param name="id">The registry entry identifier.</param>
    /// <param name="model">The exception.</param>
    [HttpPost]
    [ActionName(nameof(Raise))]
    [Admin("children/{id}/limits/raise", "TenantHierarchyChildrenRaiseLimit")]
    public async Task<IActionResult> RaisePost(string id, RaiseLimitViewModel model)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        if (await FindAsync(id) is not { Entry.Plan.Limits.Count: > 0 } info)
        {
            return NotFound();
        }

        if (model.Limit is null)
        {
            ModelState.AddModelError(nameof(model.Limit), S["Enter the higher limit."]);
        }

        if (model.EndsOn is null)
        {
            ModelState.AddModelError(nameof(model.EndsOn), S["Choose the last day."]);
        }

        if (string.IsNullOrWhiteSpace(model.Reason))
        {
            ModelState.AddModelError(nameof(model.Reason), S["Enter why the limit is higher for a while."]);
        }

        if (ModelState.IsValid)
        {
            var result = await _manager.RaiseLimitAsync(
                id,
                new ChildTenantLimitException
                {
                    Kind = model.Kind,
                    Limit = model.Limit.Value,
                    EndsOn = model.EndsOn.Value,
                    Reason = model.Reason,
                    GrantedBy = User.Identity?.Name,
                },
                await _calendar.GetTodayAsync());

            if (result.Succeeded)
            {
                await _notifier.SuccessAsync(H["The limit of {0} is higher until {1}.", info.Entry.DisplayName, model.EndsOn.Value.ToString("d", CultureInfo.CurrentCulture)]);

                return RedirectToAction(nameof(Index), new { id });
            }

            ModelState.AddModelError(string.Empty, result.Error);
        }

        return View(await PopulateAsync(info, model));
    }

    /// <summary>
    /// Ends a higher limit before its last day.
    /// </summary>
    /// <param name="id">The registry entry identifier.</param>
    /// <param name="kind">The kind of limit.</param>
    [HttpPost]
    [Admin("children/{id}/limits/end", "TenantHierarchyChildrenEndRaisedLimit")]
    public async Task<IActionResult> End(string id, string kind)
    {
        if (!await CanManageAsync())
        {
            return Forbid();
        }

        var result = await _manager.EndRaisedLimitAsync(id, kind);

        if (result.Succeeded)
        {
            await _notifier.SuccessAsync(H["The limit of the plan applies again."]);
        }
        else
        {
            await _notifier.ErrorAsync(H["{0}", result.Error]);
        }

        return RedirectToAction(nameof(Index), new { id });
    }

    private async Task<bool> CanManageAsync()
        => _shellSettings.IsParentTenant() && await _authorizationService.AuthorizeAsync(User, TenantHierarchyPermissions.ManageChildTenants);

    private async Task<ChildTenantInfo> FindAsync(string id)
        => await _broker.GetChildAsync(id) is { } info && info.State != ChildTenantRuntimeState.ChangedByPlatform ? info : null;

    // What was posted is shown again as it was typed.
    private async Task<ChildLimitsViewModel> BuildAsync(ChildTenantInfo info, IList<ChildLimitRowViewModel> posted)
    {
        var usages = await _broker.GetChildUsageAsync(info.Entry.EntryId, cancellationToken: HttpContext.RequestAborted);
        var limits = info.Entry.Plan?.Limits ?? [];
        var model = new ChildLimitsViewModel
        {
            Info = info,
            Labels = _labelsProvider.GetLabels(),
            Today = await _calendar.GetTodayAsync(),
        };

        foreach (var kind in usages.Select(usage => usage.Kind).Concat(limits.Keys.Order(StringComparer.OrdinalIgnoreCase)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var usage = usages.FirstOrDefault(candidate => string.Equals(candidate.Kind, kind, StringComparison.OrdinalIgnoreCase));
            var typed = posted?.FirstOrDefault(row => string.Equals(row.Kind, kind, StringComparison.OrdinalIgnoreCase));

            model.Rows.Add(new ChildLimitRowViewModel
            {
                Kind = kind,
                Limit = posted is not null ? typed?.Limit : limits.TryGetValue(kind, out var limit) ? limit : null,
                Name = usage?.Name ?? kind,
                Description = usage?.Description,
                Used = usage?.Used,
            });
        }

        foreach (var row in (posted ?? []).Where(row => (row.Limit is not null || !string.IsNullOrEmpty(row.Kind)) && !model.Rows.Any(known => !known.IsNew && string.Equals(known.Kind, row.Kind, StringComparison.OrdinalIgnoreCase))).ToArray())
        {
            model.Rows.Add(new ChildLimitRowViewModel { IsNew = true, Kind = row.Kind, Limit = row.Limit });
        }

        for (var i = 0; i < model.Rows.Count; i++)
        {
            model.Rows[i].Key = i.ToString(CultureInfo.InvariantCulture);
        }

        return model;
    }

    private async Task<RaiseLimitViewModel> PopulateAsync(ChildTenantInfo info, RaiseLimitViewModel model)
    {
        var names = (await _broker.GetChildUsageAsync(info.Entry.EntryId, cancellationToken: HttpContext.RequestAborted)).ToDictionary(usage => usage.Kind, usage => usage.Name, StringComparer.OrdinalIgnoreCase);

        model.Info = info;
        model.Labels = _labelsProvider.GetLabels();
        model.Today = await _calendar.GetTodayAsync();
        model.Kinds = [.. info.Entry.Plan.Limits.Select(limit => new SelectListItem(S["{0} (now {1})", names.GetValueOrDefault(limit.Key, limit.Key), limit.Value.ToString("N0", CultureInfo.CurrentCulture)], limit.Key))];

        return model;
    }
}
