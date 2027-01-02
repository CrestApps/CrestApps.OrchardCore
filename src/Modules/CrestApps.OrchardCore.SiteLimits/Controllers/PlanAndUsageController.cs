using CrestApps.OrchardCore.SiteLimits.Core.Services;
using CrestApps.OrchardCore.SiteLimits.Models;
using CrestApps.OrchardCore.SiteLimits.Services;
using CrestApps.OrchardCore.SiteLimits.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.Admin;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.SiteLimits.Controllers;

/// <summary>
/// Shows the plan of the site and what is used of it.
/// </summary>
[Feature(SiteLimitsConstants.Feature)]
public sealed class PlanAndUsageController : Controller
{
    private readonly IAuthorizationService _authorizationService;
    private readonly ISiteLimitService _limitService;
    private readonly SitePlanLimits _planLimits;
    private readonly IEnumerable<ISiteUsageMeter> _meters;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlanAndUsageController"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="limitService">The limits of the site.</param>
    /// <param name="planLimits">The plan of the site.</param>
    /// <param name="meters">What the site counts.</param>
    public PlanAndUsageController(
        IAuthorizationService authorizationService,
        ISiteLimitService limitService,
        SitePlanLimits planLimits,
        IEnumerable<ISiteUsageMeter> meters)
    {
        _authorizationService = authorizationService;
        _limitService = limitService;
        _planLimits = planLimits;
        _meters = meters;
    }

    /// <summary>
    /// Shows the page.
    /// </summary>
    [HttpGet]
    [Admin("plan-and-usage", "PlanAndUsage")]
    public async Task<IActionResult> Index()
    {
        if (!await _authorizationService.AuthorizeAsync(User, SiteLimitsPermissions.ViewPlanAndUsage))
        {
            return Forbid();
        }

        var plan = _planLimits.GetPlan();

        return View(new PlanAndUsageViewModel
        {
            HasPlan = plan is not null,
            PlanName = plan?.Name,
            Usages = [.. (await _limitService.MeasureAllAsync(HttpContext.RequestAborted)).Select(CreateUsage).OrderByDescending(usage => usage.Level).ThenBy(usage => usage.Name, StringComparer.CurrentCulture)],
        });
    }

    private SiteUsageViewModel CreateUsage(SiteUsage usage)
    {
        var meter = _meters.FirstOrDefault(candidate => string.Equals(candidate.Kind, usage.Kind, StringComparison.OrdinalIgnoreCase));

        return new SiteUsageViewModel
        {
            Kind = usage.Kind,
            Name = meter?.DisplayName.Value ?? usage.Kind,
            Description = meter?.Description.Value,
            Used = usage.Used is { } used ? Format(used) : null,
            Limit = usage.Limit is { } limit ? Format(limit) : null,
            Percent = usage is { Limit: { } most, Used: { } now } ? most == 0 ? 100 : (int)Math.Min(100, now * 100m / most) : 0,
            Level = usage.Level,
            RaisedUntil = usage.Exception?.EndsOn,
        };

        string Format(long amount)
            => meter?.Format(amount) ?? amount.ToString("N0", System.Globalization.CultureInfo.CurrentCulture);
    }
}
