using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Subscriptions.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Models;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Migrations;
using CrestApps.OrchardCore.Subscriptions.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.Data;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Entities;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Subscriptions.Drivers;

/// <summary>
/// Displays and updates the settings sold sites are created with: the database they are created on.
/// </summary>
public sealed class SubscriptionOnboardingSettingsDisplayDriver : SiteDisplayDriver<SubscriptionOnboardingSettings>
{
    private static readonly LocalizationSource _tenantOnboardingSource = LocalizationSource.Create<SubscriptionOnboardingSettingsDisplayDriver>("Tenant onboarding");
    private static readonly LocalizationSource _databaseSource = LocalizationSource.Create<SubscriptionOnboardingSettingsDisplayDriver>("Database");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _serviceProvider;
    private readonly IEnumerable<DatabaseProvider> _databaseProviders;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionOnboardingSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor used to read the current user.</param>
    /// <param name="authorizationService">The authorization service used to check access to the settings.</param>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="databaseProviders">The database providers Orchard Core can create a site on.</param>
    /// <param name="stringLocalizer">The localizer used for validation messages.</param>
    public SubscriptionOnboardingSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IServiceProvider serviceProvider,
        IEnumerable<DatabaseProvider> databaseProviders,
        IStringLocalizer<SubscriptionOnboardingSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _serviceProvider = serviceProvider;
        _databaseProviders = databaseProviders;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the settings group where the subscription onboarding editor is displayed.
    /// </summary>
    protected override string SettingsGroupId
        => SubscriptionSettingsDisplayDriver.GroupId;

    /// <summary>
    /// Builds the subscription onboarding settings editor when the current user can manage subscription settings.
    /// The stored connection string is never sent back to the browser.
    /// </summary>
    /// <param name="site">The site model that owns the settings.</param>
    /// <param name="settings">The subscription onboarding settings being edited.</param>
    /// <param name="context">The editor build context.</param>
    /// <returns>The display result that renders the onboarding settings editor, or <see langword="null"/> when access is denied.</returns>
    public override async Task<IDisplayResult> EditAsync(ISite site, SubscriptionOnboardingSettings settings, BuildEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, SubscriptionPermissions.ManageSubscriptionSettings))
        {
            return null;
        }

        return Initialize<SubscriptionOnboardingSettingsViewModel>("SubscriptionOnboardingSettings_Edit", model =>
        {
            model.DatabaseProvider = settings.DatabaseProvider;
            model.ConnectionString = new StoredSecret(settings.ProtectedConnectionString, settings.ConnectionStringSecretName).ToInput();
            model.HasConnectionString = new StoredSecret(settings.ProtectedConnectionString, settings.ConnectionStringSecretName).IsSet;
            model.Schema = settings.Schema;
            model.AllowCustomPrefix = settings.AllowCustomPrefix;
            model.AllowCustomDomains = settings.AllowCustomDomains;
            model.AllowPrefixOnStoreHost = settings.AllowPrefixOnStoreHost;
            model.ReservedPrefixes = string.Join(", ", settings.ReservedPrefixes ?? SubscriptionOnboardingSettings.DefaultReservedPrefixes);
            model.ReservedHosts = string.Join(", ", settings.ReservedHosts ?? []);
            model.BaseDomain = settings.BaseDomain;
            model.GivesSoldSitesAnAddress = settings.GivesSoldSitesAnAddress();
            model.DatabaseProviders = _databaseProviders
                .Where(provider => !string.Equals(provider.Value, SubscriptionOnboardingSettings.DefaultDatabaseProvider, StringComparison.OrdinalIgnoreCase))
                .Select(provider => new SelectListItem(provider.Name, provider.Value));
        }).Location(l => l.Zone("Content", "5").Tab(_tenantOnboardingSource, "5").Card(_databaseSource, "10"))
        .OnGroup(SettingsGroupId);
    }

    /// <summary>
    /// Validates and updates the subscription onboarding settings from the submitted editor values. A blank
    /// connection string keeps the stored one as long as the provider is unchanged; a new one is protected before
    /// it is stored.
    /// </summary>
    /// <param name="site">The site model that owns the settings.</param>
    /// <param name="settings">The subscription onboarding settings being updated.</param>
    /// <param name="context">The editor update context.</param>
    /// <returns>The display result that renders the updated onboarding settings editor, or <see langword="null"/> when access is denied.</returns>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, SubscriptionOnboardingSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, SubscriptionPermissions.ManageSubscriptionSettings))
        {
            return null;
        }

        var model = new SubscriptionOnboardingSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var providerValue = string.IsNullOrWhiteSpace(model.DatabaseProvider)
            ? null
            : model.DatabaseProvider.Trim();
        var provider = providerValue is null
            ? null
            : _databaseProviders.FirstOrDefault(candidate => string.Equals(candidate.Value, providerValue, StringComparison.OrdinalIgnoreCase));

        var allowed = SubscriptionOnboardingUpgrade.GetAllowedAddresses(settings);

        // Where a sold site may answer. The admin prefix and the default tenant's hosts are reserved whatever is typed here.
        settings.AllowCustomPrefix = model.AllowCustomPrefix;
        settings.AllowCustomDomains = model.AllowCustomDomains;
        settings.AllowPrefixOnStoreHost = model.AllowPrefixOnStoreHost;
        settings.ReservedPrefixes = SplitList(model.ReservedPrefixes);
        settings.ReservedHosts = SplitList(model.ReservedHosts);
        settings.BaseDomain = string.IsNullOrWhiteSpace(model.BaseDomain) ? null : model.BaseDomain.Trim().Trim('.').ToLowerInvariant();

        // The default tenant normally has no host names, so the operator's own domains are only known from this list (and
        // the site's base URL). A buyer could otherwise take an alias of the store, such as www.operator.com.
        if (settings.AllowCustomDomains && settings.ReservedHosts.Length == 0)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ReservedHosts), S["List your own domains under reserved host names before you let buyers use domains of their own."]);
        }

        if (providerValue is not null && provider is null)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.DatabaseProvider), S["The database provider '{0}' isn't available.", providerValue]);

            return await EditAsync(site, settings, context);
        }

        var connectionString = default(StoredSecret);

        if (provider is { HasConnectionString: true })
        {
            // A stored connection string belongs to the provider it was entered for.
            var stored = string.Equals(settings.DatabaseProvider, provider.Value, StringComparison.OrdinalIgnoreCase)
                ? new StoredSecret(settings.ProtectedConnectionString, settings.ConnectionStringSecretName)
                : default;

            connectionString = await _serviceProvider.ApplySecretAsync(SubscriptionConstants.ProtectorPurposes.OnboardingConnectionString, stored, model.ConnectionString, context.Updater.ModelState, $"{Prefix}.{nameof(model.ConnectionString)}");

            if (!connectionString.IsSet)
            {
                // A site cannot be created without a database, and the buyer never sees this screen, so a provider
                // that needs a connection string has to have one before anything is sold.
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.ConnectionString), S["A connection string is required for the '{0}' provider.", provider.Name]);

                return await EditAsync(site, settings, context);
            }
        }

        settings.DatabaseProvider = provider?.Value;
        settings.Schema = string.IsNullOrWhiteSpace(model.Schema) ? null : model.Schema.Trim();
        (settings.ProtectedConnectionString, settings.ConnectionStringSecretName) = connectionString;

        // The upgrade of a store turns some of these settings on. One an operator changed is decided, and is left as it is;
        // saving the page for something else decides nothing.
        var changed = allowed ^ SubscriptionOnboardingUpgrade.GetAllowedAddresses(settings);

        if (changed != SoldSiteAddresses.None)
        {
            var upgrade = site.GetOrCreate<OnboardingSettingsUpgrade>();

            upgrade.Decided |= changed;
            site.Put(upgrade);
        }

        return await EditAsync(site, settings, context);
    }

    private static string[] SplitList(string value)
        => string.IsNullOrWhiteSpace(value)
            ? []
            : [.. value.Split([',', ';', ' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase)];
}
