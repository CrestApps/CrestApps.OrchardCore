using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Shipping.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Shipping.Drivers;

/// <summary>
/// The fields every shipping method has.
/// </summary>
internal sealed class ShippingMethodDisplayDriver : DisplayDriver<ShippingMethod>
{
    private readonly IEnumerable<IShippingRateProvider> _providers;
    private readonly ShippingMethodRules _rules;
    private readonly IProductCurrencyProvider _currencyProvider;
    private readonly ISiteService _siteService;

    internal readonly IStringLocalizer S;

    public ShippingMethodDisplayDriver(
        IEnumerable<IShippingRateProvider> providers,
        ShippingMethodRules rules,
        IProductCurrencyProvider currencyProvider,
        ISiteService siteService,
        IStringLocalizer<ShippingMethodDisplayDriver> stringLocalizer)
    {
        _providers = providers;
        _rules = rules;
        _currencyProvider = currencyProvider;
        _siteService = siteService;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(ShippingMethod method, BuildEditorContext context)
    {
        return Combine(
            Initialize<ShippingMethodViewModel>("ShippingMethodFields_Edit", model => FillAsync(model, method))
                .Location(l => l.Zone("Content", "1").Card(S["Method"], "10")),
            Initialize<ShippingMethodViewModel>("ShippingMethodFieldsCurrency_Edit", model => FillAsync(model, method))
                .Location(l => l.Zone("Content", "2").Card(S["Currency and Tax"], "20")),
            Initialize<ShippingMethodViewModel>("ShippingMethodFieldsSurcharges_Edit", model => FillAsync(model, method))
                .Location(l => l.Zone("Content", "3").Card(S["Surcharges"], "30")));
    }

    private async ValueTask FillAsync(ShippingMethodViewModel model, ShippingMethod method)
    {
        var settings = await _siteService.GetSettingsAsync<ShippingSettings>();

        model.Name = method.Name;
        model.Description = method.Description;
        model.Enabled = method.Enabled;
        model.Position = method.Position;
        model.Currency = method.Currency;
        model.TaxCategoryCode = method.TaxCategoryCode;
        model.ProviderDisplayName = _providers.FirstOrDefault(provider => string.Equals(provider.Name, method.ProviderName, StringComparison.OrdinalIgnoreCase))?.DisplayName ?? method.ProviderName;
        model.Currencies = (await _currencyProvider.GetCurrenciesAsync())
            .Select(currency => new SelectListItem($"{currency.CurrencyCode} ({currency.DisplayName})", currency.CurrencyCode, string.Equals(currency.CurrencyCode, method.Currency, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        model.Surcharges = (settings.ShippingClasses ?? [])
            .Union((IEnumerable<string>)method.ClassSurcharges?.Keys ?? [], StringComparer.OrdinalIgnoreCase)
            .Select(shippingClass => new ShippingClassSurchargeViewModel
            {
                ShippingClass = shippingClass,
                Amount = method.ClassSurcharges?.TryGetValue(shippingClass, out var amount) == true ? amount : null,
            })
            .ToList();
    }

    public override async Task<IDisplayResult> UpdateAsync(ShippingMethod method, UpdateEditorContext context)
    {
        var model = new ShippingMethodViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        foreach (var (field, message) in _rules.ApplyGeneral(model, method))
        {
            context.Updater.ModelState.AddModelError(Prefix, field, message);
        }

        return Edit(method, context);
    }
}

/// <summary>
/// The settings of a flat rate method.
/// </summary>
internal sealed class FlatRateMethodDisplayDriver : ShippingMethodSettingsDisplayDriver<FlatRateSettings, FlatRateSettingsViewModel>
{
    private readonly ShippingMethodRules _rules;

    internal readonly IStringLocalizer S;

    public FlatRateMethodDisplayDriver(
        ShippingMethodRules rules,
        IStringLocalizer<FlatRateMethodDisplayDriver> stringLocalizer)
        : base(ShippingConstants.Providers.Flat, "FlatRateSettings_Edit")
    {
        _rules = rules;
        S = stringLocalizer;
    }

    protected override LocalizedString CardName
        => S["Flat Rate"];

    protected override ValueTask BuildViewModelAsync(FlatRateSettingsViewModel model, FlatRateSettings settings)
    {
        model.Amount = settings.Amount;
        model.PerItemAmount = settings.PerItemAmount;

        return ValueTask.CompletedTask;
    }

    protected override FlatRateSettings BuildSettings(FlatRateSettingsViewModel model, UpdateEditorContext context)
    {
        var errors = new List<(string Field, string Message)>();
        var settings = _rules.BuildFlatRate(model, errors);

        foreach (var (field, message) in errors)
        {
            context.Updater.ModelState.AddModelError(Prefix, field, message);
        }

        return settings;
    }
}

/// <summary>
/// The settings of a table rate method.
/// </summary>
internal sealed class TableRateMethodDisplayDriver : ShippingMethodSettingsDisplayDriver<TableRateSettings, TableRateSettingsViewModel>
{
    private const int BlankRows = 3;

    private readonly ISiteService _siteService;
    private readonly ShippingMethodRules _rules;

    internal readonly IStringLocalizer S;

    public TableRateMethodDisplayDriver(
        ISiteService siteService,
        ShippingMethodRules rules,
        IStringLocalizer<TableRateMethodDisplayDriver> stringLocalizer)
        : base(ShippingConstants.Providers.Table, "TableRateSettings_Edit")
    {
        _siteService = siteService;
        _rules = rules;
        S = stringLocalizer;
    }

    protected override LocalizedString CardName
        => S["Table Rate"];

    protected override async ValueTask BuildViewModelAsync(TableRateSettingsViewModel model, TableRateSettings settings)
    {
        model.Basis = settings.Basis;
        model.Maximum = settings.Maximum;
        model.WeightUnit = (await _siteService.GetSettingsAsync<ShippingSettings>()).WeightUnit;

        // The rows there are, then a few blank ones to add more.
        model.Rows = settings.Rows
            .OrderBy(row => row.From)
            .Select(row => new TableRateRowViewModel { From = row.From, Amount = row.Amount })
            .Concat(Enumerable.Range(0, BlankRows).Select(_ => new TableRateRowViewModel()))
            .ToList();
    }

    protected override TableRateSettings BuildSettings(TableRateSettingsViewModel model, UpdateEditorContext context)
    {
        var errors = new List<(string Field, string Message)>();
        var settings = _rules.BuildTableRate(model, errors);

        foreach (var (field, message) in errors)
        {
            context.Updater.ModelState.AddModelError(Prefix, field, message);
        }

        return settings;
    }
}

/// <summary>
/// The settings of a free shipping method.
/// </summary>
internal sealed class FreeShippingMethodDisplayDriver : ShippingMethodSettingsDisplayDriver<FreeShippingSettings, FreeShippingSettingsViewModel>
{
    private readonly ShippingMethodRules _rules;

    internal readonly IStringLocalizer S;

    public FreeShippingMethodDisplayDriver(
        ShippingMethodRules rules,
        IStringLocalizer<FreeShippingMethodDisplayDriver> stringLocalizer)
        : base(ShippingConstants.Providers.Free, "FreeShippingSettings_Edit")
    {
        _rules = rules;
        S = stringLocalizer;
    }

    protected override LocalizedString CardName
        => S["Free Shipping"];

    protected override ValueTask BuildViewModelAsync(FreeShippingSettingsViewModel model, FreeShippingSettings settings)
    {
        model.MinimumSubtotal = settings.MinimumSubtotal;

        return ValueTask.CompletedTask;
    }

    protected override FreeShippingSettings BuildSettings(FreeShippingSettingsViewModel model, UpdateEditorContext context)
    {
        var errors = new List<(string Field, string Message)>();
        var settings = _rules.BuildFreeShipping(model, errors);

        foreach (var (field, message) in errors)
        {
            context.Updater.ModelState.AddModelError(Prefix, field, message);
        }

        return settings;
    }
}

/// <summary>
/// The settings of a local delivery method.
/// </summary>
internal sealed class LocalDeliveryMethodDisplayDriver : ShippingMethodSettingsDisplayDriver<LocalDeliverySettings, LocalDeliverySettingsViewModel>
{
    private readonly ShippingMethodRules _rules;

    internal readonly IStringLocalizer S;

    public LocalDeliveryMethodDisplayDriver(
        ShippingMethodRules rules,
        IStringLocalizer<LocalDeliveryMethodDisplayDriver> stringLocalizer)
        : base(ShippingConstants.Providers.LocalDelivery, "LocalDeliverySettings_Edit")
    {
        _rules = rules;
        S = stringLocalizer;
    }

    protected override LocalizedString CardName
        => S["Local Delivery"];

    protected override ValueTask BuildViewModelAsync(LocalDeliverySettingsViewModel model, LocalDeliverySettings settings)
    {
        model.PostalCodes = string.Join(Environment.NewLine, settings.PostalCodes ?? []);
        model.Amount = settings.Amount;
        model.FreeFromSubtotal = settings.FreeFromSubtotal;
        model.MinimumSubtotal = settings.MinimumSubtotal;

        return ValueTask.CompletedTask;
    }

    protected override LocalDeliverySettings BuildSettings(LocalDeliverySettingsViewModel model, UpdateEditorContext context)
    {
        var errors = new List<(string Field, string Message)>();
        var settings = _rules.BuildLocalDelivery(model, errors);

        foreach (var (field, message) in errors)
        {
            context.Updater.ModelState.AddModelError(Prefix, field, message);
        }

        return settings;
    }

    // One or more per line, separated by commas; a trailing * covers every code starting with what's before it.
    internal static List<string> ParsePostalCodes(string text)
        => ShippingMethodRules.ParsePostalCodes(text);
}

/// <summary>
/// The settings of a carrier rate method.
/// </summary>
internal sealed class CarrierRateMethodDisplayDriver : ShippingMethodSettingsDisplayDriver<CarrierRateSettings, CarrierRateSettingsViewModel>
{
    private readonly ICarrierProviderResolver _carriers;
    private readonly ShippingMethodRules _rules;

    internal readonly IStringLocalizer S;

    public CarrierRateMethodDisplayDriver(
        ICarrierProviderResolver carriers,
        ShippingMethodRules rules,
        IStringLocalizer<CarrierRateMethodDisplayDriver> stringLocalizer)
        : base(ShippingConstants.Providers.Carrier, "CarrierRateSettings_Edit")
    {
        _carriers = carriers;
        _rules = rules;
        S = stringLocalizer;
    }

    protected override LocalizedString CardName
        => S["Carrier Rates"];

    protected override async ValueTask BuildViewModelAsync(CarrierRateSettingsViewModel model, CarrierRateSettings settings)
    {
        model.Carriers = string.Join(", ", settings.Carriers ?? []);
        model.MaxRates = settings.MaxRates;
        model.MarkupPercent = settings.MarkupPercent;
        model.MarkupAmount = settings.MarkupAmount;
        model.FallbackAmount = settings.FallbackAmount;

        model.HasCarrierAccount = await _carriers.GetDefaultAsync() is not null;
    }

    protected override CarrierRateSettings BuildSettings(CarrierRateSettingsViewModel model, UpdateEditorContext context)
    {
        var errors = new List<(string Field, string Message)>();
        var settings = _rules.BuildCarrierRate(model, errors);

        foreach (var (field, message) in errors)
        {
            context.Updater.ModelState.AddModelError(Prefix, field, message);
        }

        return settings;
    }
}
