using CrestApps.OrchardCore.Payments.Models;
using CrestApps.OrchardCore.Products.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Subscriptions.Drivers;

/// <summary>
/// Provides the site settings editor for global subscription options.
/// </summary>
public sealed class SubscriptionSettingsDisplayDriver : SiteDisplayDriver<SubscriptionSettings>
{
    private static readonly LocalizationSource _subscriptionsSource = LocalizationSource.Create<SubscriptionSettingsDisplayDriver>("Subscriptions");

    /// <summary>
    /// The settings group identifier used for subscription settings.
    /// </summary>
    public const string GroupId = "subscriptions";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IProductCurrencyProvider _currencyProvider;

    internal IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor used to read the current user.</param>
    /// <param name="authorizationService">The authorization service used to check access to subscription settings.</param>
    /// <param name="currencyProvider">The provider of the currencies a subscription can be priced in.</param>
    /// <param name="stringLocalizer">The localizer used for validation messages.</param>
    public SubscriptionSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IProductCurrencyProvider currencyProvider,
        IStringLocalizer<SubscriptionSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _currencyProvider = currencyProvider;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the settings group used to render subscription settings.
    /// </summary>
    protected override string SettingsGroupId
        => GroupId;

    /// <summary>
    /// Builds the editor shape for subscription settings when the current user is authorized.
    /// </summary>
    /// <param name="model">The site being edited.</param>
    /// <param name="settings">The subscription settings to display.</param>
    /// <param name="context">The editor build context.</param>
    /// <returns>The display result for the subscription settings editor, or <see langword="null"/> when access is denied.</returns>
    public override async Task<IDisplayResult> EditAsync(ISite model, SubscriptionSettings settings, BuildEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, SubscriptionPermissions.ManageSubscriptionSettings))
        {
            return null;
        }

        return Initialize<SubscriptionSettingsViewModel>("SubscriptionSettings_Edit", async model =>
        {
            model.AllowGuestSignup = settings.AllowGuestSignup;
            model.Currency = settings.Currency;
            model.DunningGraceDays = settings.DunningGraceDays;
            model.Currencies = await BuildCurrencyOptionsAsync(model.Currency);
        }).Location(l => l.Zone("Content", "5").Card(_subscriptionsSource, "10"))
        .OnGroup(SettingsGroupId);
    }

    /// <summary>
    /// Updates subscription settings from the posted site settings values. Every consumer reads the settings when it
    /// needs them, so no tenant reload is needed.
    /// </summary>
    /// <param name="site">The site being updated.</param>
    /// <param name="settings">The subscription settings to update.</param>
    /// <param name="context">The editor update context.</param>
    /// <returns>The updated editor display result, or <see langword="null"/> when access is denied.</returns>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, SubscriptionSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext.User, SubscriptionPermissions.ManageSubscriptionSettings))
        {
            return null;
        }

        var model = new SubscriptionSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var normalizedCurrency = NormalizeCurrencyCode(model.Currency);

        if (string.IsNullOrEmpty(normalizedCurrency))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Currency), S["Currency is required field."]);
        }
        else if (await _currencyProvider.FindByCodeAsync(normalizedCurrency) is null)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Currency), S["Invalid currency value."]);
        }
        else
        {
            // Update the currency only if a valid value is provided, as other components may depend on the existing values.
            settings.Currency = normalizedCurrency;
        }

        if (model.DunningGraceDays is not (>= 0 and <= SubscriptionSettings.MaxDunningGraceDays))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.DunningGraceDays), S["Enter how many days a subscriber keeps access without paying, from 0 to {0}.", SubscriptionSettings.MaxDunningGraceDays]);
        }
        else
        {
            settings.DunningGraceDays = model.DunningGraceDays.Value;
        }

        settings.AllowGuestSignup = model.AllowGuestSignup;

        return await EditAsync(site, settings, context);
    }

    private async Task<IEnumerable<SelectListItem>> BuildCurrencyOptionsAsync(string selectedCurrency)
    {
        var normalizedCurrency = NormalizeCurrencyCode(selectedCurrency);
        var currencies = await _currencyProvider.GetCurrenciesAsync();
        var options = currencies
            .Select(currency => new SelectListItem($"{currency.DisplayName} ({currency.CurrencyCode})", currency.CurrencyCode)
            {
                Selected = string.Equals(currency.CurrencyCode, normalizedCurrency, StringComparison.OrdinalIgnoreCase),
            })
            .OrderBy(item => item.Text, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (!string.IsNullOrEmpty(normalizedCurrency) &&
            options.All(item => !string.Equals(item.Value, normalizedCurrency, StringComparison.OrdinalIgnoreCase)))
        {
            options.Add(new SelectListItem(normalizedCurrency, normalizedCurrency) { Selected = true });
        }

        return options;
    }

    private static string NormalizeCurrencyCode(string currencyCode)
        => string.IsNullOrWhiteSpace(currencyCode)
            ? null
            : currencyCode.Trim().ToUpperInvariant();
}
