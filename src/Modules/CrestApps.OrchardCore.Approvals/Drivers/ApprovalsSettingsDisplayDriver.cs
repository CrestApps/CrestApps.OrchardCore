using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Approvals.Drivers;

/// <summary>
/// Edits the Approvals settings under <b>Settings &gt; Approvals</b>: the Approve and Reject links of e-mailed notices.
/// </summary>
public sealed class ApprovalsSettingsDisplayDriver : SiteDisplayDriver<ApprovalsSettings>
{
    private static readonly LocalizationSource _decisionLinksSource = LocalizationSource.Create<ApprovalsSettingsDisplayDriver>("Decision links");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApprovalsSettingsDisplayDriver"/> class.
    /// </summary>
    public ApprovalsSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<ApprovalsSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => ApprovalsConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, ApprovalsSettings settings, BuildEditorContext context)
        => Initialize<ApprovalsSettingsViewModel>("ApprovalsSettings_Edit", model =>
        {
            model.SendDecisionLinks = settings.SendDecisionLinks;
            model.DecisionLinkHours = settings.DecisionLinkHours;
        }).Location(l => l.Zone("Content", "1").Card(_decisionLinksSource, "10"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ApprovalsPermissions.ManageApprovalPolicies))
        .OnGroup(SettingsGroupId);

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, ApprovalsSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ApprovalsPermissions.ManageApprovalPolicies))
        {
            return null;
        }

        var model = new ApprovalsSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.DecisionLinkHours is < 1 or > 720)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.DecisionLinkHours), S["A decision link must work for 1 to 720 hours."]);
        }

        settings.SendDecisionLinks = model.SendDecisionLinks;
        settings.DecisionLinkHours = model.DecisionLinkHours;

        return Edit(site, settings, context);
    }
}
