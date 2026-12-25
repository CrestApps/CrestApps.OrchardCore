using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Invoicing.Drivers;

/// <summary>
/// Edits the thresholds from which an estimate needs approval, an <b>Estimate Approval</b> card under
/// <b>Settings &gt; Commerce &gt; Invoicing</b>.
/// </summary>
public sealed class EstimateApprovalSettingsDisplayDriver : SiteDisplayDriver<EstimateApprovalSettings>
{
    private static readonly LocalizationSource _estimateApprovalSource = LocalizationSource.Create<EstimateApprovalSettingsDisplayDriver>("Estimate approval");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EstimateApprovalSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The accessor for the signed-in user.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EstimateApprovalSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<EstimateApprovalSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => InvoicingConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, EstimateApprovalSettings settings, BuildEditorContext context)
        => Initialize<EstimateApprovalSettingsViewModel>("EstimateApprovalSettings_Edit", model =>
        {
            model.MinimumMarginPercent = settings.MinimumMarginPercent;
            model.MaximumDiscountPercent = settings.MaximumDiscountPercent;
        }).Location(l => l.Zone("Content", "5").Card(_estimateApprovalSource, "25"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, InvoicingPermissions.ManageInvoicingSettings))
        .OnGroup(SettingsGroupId);

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, EstimateApprovalSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, InvoicingPermissions.ManageInvoicingSettings))
        {
            return null;
        }

        var model = new EstimateApprovalSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.MinimumMarginPercent is < -100m or > 100m)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MinimumMarginPercent), S["The lowest margin must be a percent between -100 and 100, or left empty."]);
        }

        if (model.MaximumDiscountPercent is < 0m or > 100m)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.MaximumDiscountPercent), S["The highest discount must be a percent between 0 and 100, or left empty."]);
        }

        settings.MinimumMarginPercent = model.MinimumMarginPercent;
        settings.MaximumDiscountPercent = model.MaximumDiscountPercent;

        return Edit(site, settings, context);
    }
}
