using CrestApps.OrchardCore.ProfessionalServices.Models;
using CrestApps.OrchardCore.ProfessionalServices.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ProfessionalServices.Drivers;

/// <summary>
/// Settings > Professional services: the default time approval period.
/// </summary>
internal sealed class ProfessionalServicesSettingsDisplayDriver : SiteDisplayDriver<ProfessionalServicesSettings>
{
    private static readonly LocalizationSource _timeApprovalSource = LocalizationSource.Create<ProfessionalServicesSettingsDisplayDriver>("Time approval");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    public ProfessionalServicesSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
    }

    protected override string SettingsGroupId
        => ProfessionalServicesConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, ProfessionalServicesSettings settings, BuildEditorContext context)
        => Initialize<ProfessionalServicesSettingsViewModel>("ProfessionalServicesSettings_Edit", model =>
        {
            model.TimeApprovalPeriod = settings.TimeApprovalPeriod;
        }).Location(l => l.Zone("Content", "1").Card(_timeApprovalSource, "1"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ProfessionalServicesPermissions.ManageProfessionalServicesSettings))
        .OnGroup(SettingsGroupId);

    public override async Task<IDisplayResult> UpdateAsync(ISite site, ProfessionalServicesSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ProfessionalServicesPermissions.ManageProfessionalServicesSettings))
        {
            return null;
        }

        var model = new ProfessionalServicesSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (ProfessionalServicesSettings.OfferedPeriods.Contains(model.TimeApprovalPeriod))
        {
            settings.TimeApprovalPeriod = model.TimeApprovalPeriod;
        }

        return Edit(site, settings, context);
    }
}
