using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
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

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// The billing review card of <b>Settings &gt; Commerce &gt; Invoicing</b>: the default grouping of invoices and the cut-off
/// day posting starts at.
/// </summary>
public sealed class BillingReviewSettingsDisplayDriver : SiteDisplayDriver<BillingReviewSettings>
{
    private static readonly LocalizationSource _billingReviewSource = LocalizationSource.Create<BillingReviewSettingsDisplayDriver>("Billing review");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnumerable<IInvoiceGroupingPolicy> _policies;

    internal readonly IStringLocalizer S;

    public BillingReviewSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IEnumerable<IInvoiceGroupingPolicy> policies,
        IStringLocalizer<BillingReviewSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _policies = policies;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId
        => InvoicingConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, BillingReviewSettings settings, BuildEditorContext context)
        => Initialize<BillingReviewSettingsViewModel>("BillingReviewSettings_Edit", model =>
        {
            model.DefaultGroupingPolicy = settings.DefaultGroupingPolicy;
            model.DefaultCutOffDays = settings.DefaultCutOffDays;
            model.Policies = InvoiceGroupingChoices.Of(_policies, S, settings.DefaultGroupingPolicy, withDefault: false);
        }).Location(l => l.Zone("Content", "5").Card(_billingReviewSource, "25"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, InvoicingPermissions.ManageInvoicingSettings))
        .OnGroup(SettingsGroupId);

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, BillingReviewSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, InvoicingPermissions.ManageInvoicingSettings))
        {
            return null;
        }

        var model = new BillingReviewSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.DefaultCutOffDays is < 0 or > 366)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.DefaultCutOffDays), S["The cut-off day must be 0 to 366 days before today."]);
        }

        settings.DefaultGroupingPolicy = string.IsNullOrWhiteSpace(model.DefaultGroupingPolicy) ? InvoicingConstants.BillingReview.CombinedPolicy : model.DefaultGroupingPolicy;
        settings.DefaultCutOffDays = model.DefaultCutOffDays;

        return Edit(site, settings, context);
    }
}
