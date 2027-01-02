using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.Drivers;

/// <summary>
/// The Insight cards card of Settings &gt; Professional services analytics: whether the nightly detection runs, and its thresholds. A value
/// out of its range is refused here; one a recipe imports is brought into its range when it is read.
/// </summary>
internal sealed class ProfessionalServicesInsightSettingsDisplayDriver : SiteDisplayDriver<ProfessionalServicesInsightSettings>
{
    private static readonly LocalizationSource _insightsSource = LocalizationSource.Create<ProfessionalServicesInsightSettingsDisplayDriver>("Insight cards");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public ProfessionalServicesInsightSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<ProfessionalServicesInsightSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => ProfessionalServicesAnalyticsConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, ProfessionalServicesInsightSettings settings, BuildEditorContext context)
        => Initialize<ProfessionalServicesInsightSettingsViewModel>("ProfessionalServicesInsightSettings_Edit", model =>
        {
            model.Enabled = settings.Enabled;
            model.VolumeWindowDays = settings.VolumeWindowDays;
            model.VolumeBaselineWindows = settings.VolumeBaselineWindows;
            model.VolumeMinimumTickets = settings.VolumeMinimumTickets;
            model.VolumeStandardDeviations = settings.VolumeStandardDeviations;
            model.VolumeMinimumIncreasePercent = settings.VolumeMinimumIncreasePercent;
            model.EndingWithinDays = settings.EndingWithinDays;
            model.BurnMinimumUsedPercent = settings.BurnMinimumUsedPercent;
            model.BurnLeadPoints = settings.BurnLeadPoints;
            model.MarginDays = settings.MarginDays;
            model.MinimumMarginPercent = settings.MinimumMarginPercent;
            model.SlaBreachDays = settings.SlaBreachDays;
            model.SlaBreachMinimum = settings.SlaBreachMinimum;
        }).Location(l => l.Zone("Content", "5").Card(_insightsSource, "5"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesAnalyticsSettings))
        .OnGroup(SettingsGroupId);

    public override async Task<IDisplayResult> UpdateAsync(ISite site, ProfessionalServicesInsightSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesAnalyticsSettings))
        {
            return null;
        }

        var model = new ProfessionalServicesInsightSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        void Check(bool valid, string field, LocalizedString message)
        {
            if (!valid)
            {
                context.Updater.ModelState.AddModelError(Prefix, field, message);
            }
        }

        Check(model.VolumeWindowDays is >= 1 and <= 31, nameof(model.VolumeWindowDays), S["Compare between 1 and 31 days."]);
        Check(model.VolumeBaselineWindows is >= 2 and <= 26, nameof(model.VolumeBaselineWindows), S["Use between 2 and 26 earlier windows."]);
        Check(model.VolumeMinimumTickets >= 1, nameof(model.VolumeMinimumTickets), S["A spike needs at least 1 ticket."]);
        Check(model.VolumeStandardDeviations is >= 0 and <= 10, nameof(model.VolumeStandardDeviations), S["Use between 0 and 10 standard deviations."]);
        Check(model.VolumeMinimumIncreasePercent is >= 0 and <= 1_000, nameof(model.VolumeMinimumIncreasePercent), S["Use an increase between 0% and 1,000%."]);
        Check(model.EndingWithinDays is >= 0 and <= 365, nameof(model.EndingWithinDays), S["Use between 0 and 365 days."]);
        Check(model.BurnMinimumUsedPercent is >= 0 and <= 100, nameof(model.BurnMinimumUsedPercent), S["Use a share between 0% and 100%."]);
        Check(model.BurnLeadPoints is >= 1 and <= 100, nameof(model.BurnLeadPoints), S["Use between 1 and 100 points."]);
        Check(model.MarginDays is >= 7 and <= 366, nameof(model.MarginDays), S["Measure the margin over 7 to 366 days."]);
        Check(model.MinimumMarginPercent is >= -100 and <= 100, nameof(model.MinimumMarginPercent), S["Use a margin between -100% and 100%."]);
        Check(model.SlaBreachDays is >= 1 and <= 366, nameof(model.SlaBreachDays), S["Use between 1 and 366 days."]);
        Check(model.SlaBreachMinimum is >= 0 and <= 1_000, nameof(model.SlaBreachMinimum), S["Use between 0 and 1,000 tickets."]);

        settings.Enabled = model.Enabled;
        settings.VolumeWindowDays = model.VolumeWindowDays;
        settings.VolumeBaselineWindows = model.VolumeBaselineWindows;
        settings.VolumeMinimumTickets = model.VolumeMinimumTickets;
        settings.VolumeStandardDeviations = model.VolumeStandardDeviations;
        settings.VolumeMinimumIncreasePercent = model.VolumeMinimumIncreasePercent;
        settings.EndingWithinDays = model.EndingWithinDays;
        settings.BurnMinimumUsedPercent = model.BurnMinimumUsedPercent;
        settings.BurnLeadPoints = model.BurnLeadPoints;
        settings.MarginDays = model.MarginDays;
        settings.MinimumMarginPercent = model.MinimumMarginPercent;
        settings.SlaBreachDays = model.SlaBreachDays;
        settings.SlaBreachMinimum = model.SlaBreachMinimum;

        return Edit(site, settings, context);
    }
}
