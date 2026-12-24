using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Psa.Models;
using CrestApps.OrchardCore.Psa.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Psa.Drivers;

/// <summary>
/// Settings > PSA: the default time approval period.
/// </summary>
internal sealed class PsaSettingsDisplayDriver : SiteDisplayDriver<PsaSettings>
{
    private static readonly LocalizationSource _timeApprovalSource = LocalizationSource.Create<PsaSettingsDisplayDriver>("Time approval");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    public PsaSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
    }

    protected override string SettingsGroupId
        => PsaConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, PsaSettings settings, BuildEditorContext context)
        => Initialize<PsaSettingsViewModel>("PsaSettings_Edit", model =>
        {
            model.TimeApprovalPeriod = settings.TimeApprovalPeriod;
        }).Location(l => l.Zone("Content", "1").Card(_timeApprovalSource, "1"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, PsaPermissions.ManagePsaSettings))
        .OnGroup(SettingsGroupId);

    public override async Task<IDisplayResult> UpdateAsync(ISite site, PsaSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, PsaPermissions.ManagePsaSettings))
        {
            return null;
        }

        var model = new PsaSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // The periods the editor offers.
        if (model.TimeApprovalPeriod is PayFrequency.Weekly or PayFrequency.Biweekly or PayFrequency.SemiMonthly or PayFrequency.Monthly)
        {
            settings.TimeApprovalPeriod = model.TimeApprovalPeriod;
        }

        return Edit(site, settings, context);
    }
}
