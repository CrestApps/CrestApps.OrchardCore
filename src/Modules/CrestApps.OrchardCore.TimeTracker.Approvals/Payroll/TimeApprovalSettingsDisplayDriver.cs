using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Payroll;

/// <summary>
/// Edits <b>Settings &gt; Time Approval</b>: the pay code approved time is paid under.
/// </summary>
internal sealed class TimeApprovalSettingsDisplayDriver : SiteDisplayDriver<TimeApprovalSettings>
{
    private static readonly LocalizationSource _payInputsSource = LocalizationSource.Create<TimeApprovalSettingsDisplayDriver>("Pay inputs");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IPayCodeManager _payCodes;

    internal readonly IStringLocalizer S;

    public TimeApprovalSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IPayCodeManager payCodes,
        IStringLocalizer<TimeApprovalSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _payCodes = payCodes;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => TimeTrackerConstants.ApprovalSettingsGroupId;

    public override async Task<IDisplayResult> EditAsync(ISite site, TimeApprovalSettings settings, BuildEditorContext context)
    {
        var codes = await _payCodes.ListEnabledAsync();

        return Initialize<TimeApprovalSettingsViewModel>("TimeApprovalSettings_Edit", model =>
        {
            model.PayCodeId = settings.PayCodeId;
            model.PayCodes = [.. codes.Select(code => new SelectListItem($"{code.Code} {code.Name}", code.ItemId, code.ItemId == settings.PayCodeId))];
        }).Location(l => l.Zone("Content", "1").Card(_payInputsSource, "10"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TimeTrackerPermissions.ManageTimeTrackerSettings))
        .OnGroup(SettingsGroupId);
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, TimeApprovalSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TimeTrackerPermissions.ManageTimeTrackerSettings))
        {
            return null;
        }

        var model = new TimeApprovalSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        settings.PayCodeId = string.IsNullOrWhiteSpace(model.PayCodeId) ? null : model.PayCodeId;

        return await EditAsync(site, settings, context);
    }
}
