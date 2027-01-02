using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.ProfessionalServices.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ProfessionalServices.Drivers;

/// <summary>
/// The Billing card of Settings &gt; Professional services: the default invoice grouping of billing review (plan M17), kept in the billing
/// review settings Invoicing owns, so a professional services site sets it where it sets up the rest.
/// </summary>
internal sealed class ProfessionalServicesBillingSettingsDisplayDriver : SiteDisplayDriver<BillingReviewSettings>
{
    private static readonly LocalizationSource _billingSource = LocalizationSource.Create<ProfessionalServicesBillingSettingsDisplayDriver>("Billing");

    private readonly IEnumerable<IInvoiceGroupingPolicy> _policies;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    internal readonly IStringLocalizer S;

    public ProfessionalServicesBillingSettingsDisplayDriver(
        IEnumerable<IInvoiceGroupingPolicy> policies,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IStringLocalizer<ProfessionalServicesBillingSettingsDisplayDriver> stringLocalizer)
    {
        _policies = policies;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => ProfessionalServicesConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, BillingReviewSettings settings, BuildEditorContext context)
        => Initialize<ProfessionalServicesBillingSettingsViewModel>("ProfessionalServicesBillingSettings_Edit", model =>
        {
            model.DefaultGroupingPolicy = settings.DefaultGroupingPolicy;
            model.Policies = [.. _policies
                .DistinctBy(policy => policy.Name, StringComparer.OrdinalIgnoreCase)
                .Select(policy => new SelectListItem(NameOf(policy.Name), policy.Name, string.Equals(policy.Name, settings.DefaultGroupingPolicy, StringComparison.OrdinalIgnoreCase)))];
        }).Location(l => l.Zone("Content", "5").Card(_billingSource, "5"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ProfessionalServicesPermissions.ManageProfessionalServicesSettings))
        .OnGroup(SettingsGroupId);

    public override async Task<IDisplayResult> UpdateAsync(ISite site, BillingReviewSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ProfessionalServicesPermissions.ManageProfessionalServicesSettings))
        {
            return null;
        }

        var model = new ProfessionalServicesBillingSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        settings.DefaultGroupingPolicy = string.IsNullOrWhiteSpace(model.DefaultGroupingPolicy) ? InvoicingConstants.BillingReview.CombinedPolicy : model.DefaultGroupingPolicy;

        return Edit(site, settings, context);
    }

    private string NameOf(string policy)
        => policy switch
        {
            InvoicingConstants.BillingReview.CombinedPolicy => S["One invoice for all work"],
            InvoicingConstants.BillingReview.SubjectPolicy => S["One invoice per ticket or work order"],
            "Agreement" => S["One invoice per agreement"],
            "Project" => S["One invoice per project"],
            _ => policy,
        };
}
