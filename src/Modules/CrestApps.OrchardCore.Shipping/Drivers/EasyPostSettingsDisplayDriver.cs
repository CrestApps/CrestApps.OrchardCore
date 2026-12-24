using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Shipping.Models;
using CrestApps.OrchardCore.Shipping.Services;
using CrestApps.OrchardCore.Shipping.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Entities;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Shipping.Drivers;

/// <summary>
/// The EasyPost tab of Settings › Commerce › Shipping: enabling the provider and its API key. Tracking updates are
/// set up here too, without the store entering anything: when the site has a public base URL, saving registers a
/// webhook with EasyPost, signed with a secret made for it.
/// </summary>
public sealed class EasyPostSettingsDisplayDriver : SiteDisplayDriver<EasyPostSettings>
{
    private static readonly LocalizationSource _easyPostSource = LocalizationSource.Create<EasyPostSettingsDisplayDriver>("EasyPost");

    private readonly EasyPostCarrierProvider _provider;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IDataProtectionProvider _dataProtectionProvider;
    private readonly IServiceProvider _serviceProvider;
    private readonly INotifier _notifier;

    internal readonly IStringLocalizer S;
    internal readonly IHtmlLocalizer H;

    public EasyPostSettingsDisplayDriver(
        EasyPostCarrierProvider provider,
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IDataProtectionProvider dataProtectionProvider,
        IServiceProvider serviceProvider,
        INotifier notifier,
        IStringLocalizer<EasyPostSettingsDisplayDriver> stringLocalizer,
        IHtmlLocalizer<EasyPostSettingsDisplayDriver> htmlLocalizer)
    {
        _provider = provider;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _dataProtectionProvider = dataProtectionProvider;
        _serviceProvider = serviceProvider;
        _notifier = notifier;
        S = stringLocalizer;
        H = htmlLocalizer;
    }

    protected override string SettingsGroupId
        => ShippingConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, EasyPostSettings settings, BuildEditorContext context)
        => Initialize<EasyPostSettingsViewModel>("EasyPostSettings_Edit", model =>
        {
            model.IsEnabled = settings.IsEnabled;
            model.ApiKey = settings.StoredApiKey.ToInput();
            model.HasApiKey = settings.StoredApiKey.IsSet;
            model.WebhookUrl = settings.WebhookId is null ? null : settings.WebhookUrl;
            model.PublicWebhookUrl = WebhookUrlFor(site.BaseUrl);
        }).Location(l => l.Zone("Content", "5").Tab(_easyPostSource, "5").Card(_easyPostSource, "10"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ShippingPermissions.ManageShipping))
        .OnGroup(SettingsGroupId);

    public override async Task<IDisplayResult> UpdateAsync(ISite site, EasyPostSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, ShippingPermissions.ManageShipping))
        {
            return null;
        }

        var model = new EasyPostSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var providers = site.GetOrCreate<CarrierProviderSettings>();

        if (!model.IsEnabled)
        {
            if (settings.IsEnabled && string.Equals(providers.DefaultProviderName, EasyPostCarrierProvider.TechnicalName, StringComparison.OrdinalIgnoreCase))
            {
                await _notifier.WarningAsync(H["EasyPost was the default carrier provider. Carrier rates and labels are off until you choose another default provider."]);

                providers.DefaultProviderName = null;
                site.Put(providers);
            }

            settings.IsEnabled = false;

            return Edit(site, settings, context);
        }

        settings.IsEnabled = true;

        var previousKey = settings.StoredApiKey;

        (settings.ApiKey, settings.ApiKeySecretName) = await _serviceProvider.ApplySecretAsync(EasyPostCarrierProvider.ProtectionPurpose, settings.StoredApiKey, model.ApiKey, context.Updater.ModelState, $"{Prefix}.{nameof(model.ApiKey)}");

        if (!settings.StoredApiKey.IsSet)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ApiKey), S["Enter the API key from your EasyPost dashboard."]);
        }

        // Nothing is saved then, but EasyPost would have replaced its webhook: the new one's id and signing secret would be
        // lost, and tracking updates would fail their check.
        if (!context.Updater.ModelState.IsValid)
        {
            return Edit(site, settings, context);
        }

        await RegisterWebhookAsync(site, settings, await _provider.ReadApiKeyAsync(settings), keyChanged: settings.StoredApiKey != previousKey);

        // Enabling the only provider makes it the default.
        if (string.IsNullOrEmpty(providers.DefaultProviderName))
        {
            providers.DefaultProviderName = EasyPostCarrierProvider.TechnicalName;
            site.Put(providers);
        }

        return Edit(site, settings, context);
    }

    // A webhook for the site's public address, made once and again when the address or the account changes. Saving
    // doesn't fail when EasyPost refuses it: the store is told why, and rates and labels work without it.
    private async Task RegisterWebhookAsync(ISite site, EasyPostSettings settings, string apiKey, bool keyChanged)
    {
        var url = WebhookUrlFor(site.BaseUrl);

        if (url is null || string.IsNullOrEmpty(apiKey) || (!keyChanged && settings.WebhookId is not null && settings.WebhookUrl == url))
        {
            return;
        }

        // The old webhook belongs to the same account unless the key changed; then it's the other account's to remove.
        if (!keyChanged && settings.WebhookId is not null)
        {
            await _provider.DeleteWebhookAsync(apiKey, settings.WebhookId);
        }

        var (webhookId, secret, error) = await _provider.RegisterWebhookAsync(apiKey, url);

        if (webhookId is null)
        {
            await _notifier.WarningAsync(H["EasyPost didn't register the tracking updates webhook: {0}", error]);

            return;
        }

        settings.WebhookId = webhookId;
        settings.WebhookUrl = url;
        settings.WebhookSecret = _dataProtectionProvider.ProtectSetting(EasyPostCarrierProvider.ProtectionPurpose, secret);
    }

    // EasyPost can only call a public https address, never the developer's own machine.
    internal static string WebhookUrlFor(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.IsLoopback ||
            uri.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith(".test", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return baseUrl.TrimEnd('/') + "/" + ShippingConstants.EasyPostWebhookPath;
    }
}
