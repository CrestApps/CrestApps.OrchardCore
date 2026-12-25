using CrestApps.OrchardCore.ResourcePlanning.Models;
using CrestApps.OrchardCore.ResourcePlanning.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ResourcePlanning.Drivers;

/// <summary>
/// Shows and saves the site's resource planning defaults under Settings > Resource Planning.
/// </summary>
internal sealed class ResourcePlanningSettingsDisplayDriver : SiteDisplayDriver<ResourcePlanningSettings>
{
    private static readonly LocalizationSource _capacitySource = LocalizationSource.Create<ResourcePlanningSettingsDisplayDriver>("Capacity");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public ResourcePlanningSettingsDisplayDriver(IHttpContextAccessor httpContextAccessor, IAuthorizationService authorizationService, IStringLocalizer<ResourcePlanningSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId => ResourcePlanningConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, ResourcePlanningSettings settings, BuildEditorContext context)
        => Initialize<ResourcePlanningSettingsViewModel>("ResourcePlanningSettings_Edit", model =>
        {
            model.DefaultHoursPerDay = CapacityProfileDisplayDriver.Hours(settings.DefaultMinutesPerDay) ?? 0;
            model.DefaultWorkDays = [.. settings.DefaultWorkDays ?? []];
            model.HolidayScheduleId = settings.HolidayScheduleId;
            model.DefaultUtilizationTargetPercent = settings.DefaultUtilizationTargetPercent;
        })
        .Location(l => l.Zone("Content", "1").Card(_capacitySource, "10"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ResourcePlanningPermissions.ManageCapacityProfiles))
        .OnGroup(SettingsGroupId);

    public override async Task<IDisplayResult> UpdateAsync(ISite site, ResourcePlanningSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ResourcePlanningPermissions.ManageCapacityProfiles))
        {
            return null;
        }

        var model = new ResourcePlanningSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.DefaultHoursPerDay is < 0 or > 24)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.DefaultHoursPerDay), S["A work day has from 0 to 24 hours."]);
        }

        if (model.DefaultUtilizationTargetPercent is < 0 or > 200)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.DefaultUtilizationTargetPercent), S["The utilization target is between 0 and 200 percent."]);
        }

        settings.DefaultMinutesPerDay = CapacityProfileDisplayDriver.Minutes(Math.Clamp(model.DefaultHoursPerDay, 0, 24)) ?? 0;
        settings.DefaultWorkDays = [.. (model.DefaultWorkDays ?? []).Distinct()];
        settings.HolidayScheduleId = string.IsNullOrEmpty(model.HolidayScheduleId) ? null : model.HolidayScheduleId;
        settings.DefaultUtilizationTargetPercent = Math.Clamp(model.DefaultUtilizationTargetPercent, 0, 200);

        return Edit(site, settings, context);
    }
}
