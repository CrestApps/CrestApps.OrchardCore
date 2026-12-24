using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.Marketplace.Models;
using CrestApps.OrchardCore.Marketplace.Services;
using CrestApps.OrchardCore.Marketplace.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Shapes;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Marketplace.Drivers;

/// <summary>
/// The Vendor part's editor: which vendor a product is sold for. Only someone who manages the marketplace changes it:
/// the vendor is who a sale's earnings are paid to.
/// </summary>
internal sealed class VendorPartDisplayDriver : ContentPartDisplayDriver<VendorPart>
{
    private readonly IVendorStore _vendors;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public VendorPartDisplayDriver(
        IVendorStore vendors,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor)
    {
        _vendors = vendors;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
    }

    public override IDisplayResult Edit(VendorPart part, BuildPartEditorContext context)
        => Initialize<VendorPartViewModel>(GetEditorShapeType(context), async model =>
        {
            model.VendorId = part.VendorId;
            model.Vendors = [.. (await _vendors.ListAllAsync()).Select(vendor => (vendor.ItemId, vendor.Name))];
        });

    public override async Task<IDisplayResult> UpdateAsync(VendorPart part, UpdatePartEditorContext context)
    {
        var model = new VendorPartViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (_httpContextAccessor.HttpContext?.User is not { } user || !await _authorizationService.AuthorizeAsync(user, MarketplacePermissions.ManageMarketplace))
        {
            return Edit(part, context);
        }

        part.VendorId = string.IsNullOrEmpty(model.VendorId) || await _vendors.FindByIdAsync(model.VendorId) is null ? null : model.VendorId;

        return Edit(part, context);
    }
}

/// <summary>
/// Renders a vendor as a row of the vendors admin list, in both of its layouts (List and Grid).
/// </summary>
internal sealed class VendorDisplayDriver : DisplayDriver<Vendor>
{
    public override IDisplayResult Display(Vendor vendor, BuildDisplayContext context)
    {
        if (context.DisplayType is not (OrchardCoreConstants.DisplayType.SummaryAdmin or OrchardCoreConstants.DisplayType.SummaryAdminGrid))
        {
            return null;
        }

        if (context.Shape is Shape rowShape)
        {
            rowShape.Classes.Add("item");
            rowShape.Attributes["data-filter-value"] = vendor.Name?.ToLowerInvariant() ?? string.Empty;
        }

        return Combine(
            View("Vendor_Fields_SummaryAdmin", vendor)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Content:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Name:1"),
            View("Vendor_Description_SummaryAdmin", vendor)
                .Location(OrchardCoreConstants.DisplayType.SummaryAdmin, "Description:1")
                .Location(OrchardCoreConstants.DisplayType.SummaryAdminGrid, "Payouts:1"),
            View("Vendor_Buttons_SummaryAdmin", vendor).Location("Actions:5"));
    }
}

/// <summary>
/// Settings › Commerce › Marketplace: the store's commission and when vendors' earnings are released.
/// </summary>
internal sealed class MarketplaceSettingsDisplayDriver : SiteDisplayDriver<MarketplaceSettings>
{
    private static readonly LocalizationSource _commissionSource = LocalizationSource.Create<MarketplaceSettingsDisplayDriver>("Commission");
    private static readonly LocalizationSource _holdingSalesSource = LocalizationSource.Create<MarketplaceSettingsDisplayDriver>("Holding sales");
    private static readonly LocalizationSource _payoutsSource = LocalizationSource.Create<MarketplaceSettingsDisplayDriver>("Payouts");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnumerable<IVendorPayoutProvider> _payoutProviders;

    internal readonly IStringLocalizer S;

    public MarketplaceSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IEnumerable<IVendorPayoutProvider> payoutProviders,
        IStringLocalizer<MarketplaceSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _payoutProviders = payoutProviders;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => MarketplaceConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, MarketplaceSettings settings, BuildEditorContext context)
    {
        return Combine(
            Initialize<MarketplaceSettingsViewModel>("MarketplaceSettings_Edit", model => Fill(model, settings))
                .Location(l => l.Zone("Content", "1").Card(_commissionSource, "10"))
                .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, MarketplacePermissions.ManageMarketplace))
                .OnGroup(SettingsGroupId),
            Initialize<MarketplaceSettingsViewModel>("MarketplaceSettingsRelease_Edit", model => Fill(model, settings))
                .Location(l => l.Zone("Content", "2").Card(_holdingSalesSource, "20"))
                .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, MarketplacePermissions.ManageMarketplace))
                .OnGroup(SettingsGroupId),
            Initialize<MarketplaceSettingsViewModel>("MarketplaceSettingsPayouts_Edit", model => Fill(model, settings))
                .Location(l => l.Zone("Content", "3").Card(_payoutsSource, "30"))
                .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, MarketplacePermissions.ManageMarketplace))
                .OnGroup(SettingsGroupId));
    }

    private void Fill(MarketplaceSettingsViewModel model, MarketplaceSettings settings)
    {
        model.CommissionPercent = settings.CommissionPercent;
        model.HoldDays = settings.HoldDays;
        model.ReleaseOnFulfillment = settings.ReleaseOnFulfillment;
        model.AutomaticPayouts = settings.AutomaticPayouts;
        model.DefaultCountry = settings.DefaultCountry;
        model.PayoutProvider = settings.PayoutProvider;
        model.PayoutProviders = [.. _payoutProviders.Select(provider => provider.Name)];
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, MarketplaceSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, MarketplacePermissions.ManageMarketplace))
        {
            return null;
        }

        var model = new MarketplaceSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // Empty, out of range or unreadable (a model error from the binder) keeps the stored commission.
        if (model.CommissionPercent is not (>= 0m and <= 100m))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.CommissionPercent), S["Enter the commission as a percent from 0 to 100, such as 10 or 12.5."]);
        }
        else
        {
            settings.CommissionPercent = model.CommissionPercent.Value;
        }

        settings.HoldDays = Math.Clamp(model.HoldDays, 0, 365);
        settings.ReleaseOnFulfillment = model.ReleaseOnFulfillment;
        settings.AutomaticPayouts = model.AutomaticPayouts;
        settings.PayoutProvider = _payoutProviders.Any(provider => string.Equals(provider.Name, model.PayoutProvider, StringComparison.OrdinalIgnoreCase))
            ? model.PayoutProvider
            : null;
        settings.DefaultCountry = CountryCodeUtility.IsCountryCode(model.DefaultCountry) ? CountryCodeUtility.Normalize(model.DefaultCountry) : settings.DefaultCountry;

        return Edit(site, settings, context);
    }
}
