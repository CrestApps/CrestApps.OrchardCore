using CrestApps.OrchardCore.Addresses;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Taxation.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Options;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Secrets;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Taxation.TaxJar;

[Feature(TaxationConstants.Feature.TaxJar)]
public sealed class TaxJarStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddHttpClient(TaxJarTaxDeterminationProvider.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(10));
        services.AddTransient<IConfigureOptions<TaxJarOptions>, TaxJarOptionsConfiguration>();
        services.AddSignalOptionsChangeTokenSource<TaxJarOptions>();
        services.AddSecretOptionsCache<TaxJarOptions>();
        services.AddTaxDeterminationProvider<TaxJarTaxDeterminationProvider>();
        services.AddSiteDisplayDriver<TaxJarSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(TaxJarSettingsDisplayDriver.GroupId, TaxationPermissions.ManageTaxation);
        services.AddNavigationProvider<TaxJarAdminMenu>();
    }
}

/// <summary>
/// Commerce › Taxation › TaxJar: the token, the sandbox switch and the countries TaxJar works tax out for. The token is
/// never shown again once saved; saving refreshes the <see cref="TaxJarOptions"/> so the new settings are used at once.
/// </summary>
public sealed class TaxJarSettingsDisplayDriver : SiteDisplayDriver<TaxJarSettings>
{
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<TaxJarSettingsDisplayDriver>("Connection");
    private static readonly LocalizationSource _countriesSource = LocalizationSource.Create<TaxJarSettingsDisplayDriver>("Countries");

    public const string GroupId = "taxjar";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _serviceProvider;
    private readonly IOptionsUpdateNotifier _optionsUpdateNotifier;

    internal readonly IStringLocalizer S;

    public TaxJarSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IServiceProvider serviceProvider,
        IOptionsUpdateNotifier optionsUpdateNotifier,
        IStringLocalizer<TaxJarSettingsDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _serviceProvider = serviceProvider;
        _optionsUpdateNotifier = optionsUpdateNotifier;
    }

    protected override string SettingsGroupId
        => GroupId;

    public override IDisplayResult Edit(ISite site, TaxJarSettings settings, BuildEditorContext context)
        => Combine(
            Initialize<TaxJarSettingsViewModel>("TaxJarSettings_Edit", model => Populate(model, settings))
                .Location(l => l.Zone("Content", "1").Card(_connectionSource, "10"))
                .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TaxationPermissions.ManageTaxation))
                .OnGroup(SettingsGroupId),
            Initialize<TaxJarSettingsViewModel>("TaxJarSettingsCountries_Edit", model => Populate(model, settings))
                .Location(l => l.Zone("Content", "2").Card(_countriesSource, "20"))
                .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TaxationPermissions.ManageTaxation))
                .OnGroup(SettingsGroupId));

    private static void Populate(TaxJarSettingsViewModel model, TaxJarSettings settings)
    {
        model.ApiKey = settings.StoredApiKey.ToInput();
        model.HasApiKey = settings.StoredApiKey.IsSet;
        model.UseSandbox = settings.UseSandbox;
        model.Countries = string.Join(", ", settings.Countries ?? []);
    }

    public override async Task<IDisplayResult> UpdateAsync(ISite site, TaxJarSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TaxationPermissions.ManageTaxation))
        {
            return null;
        }

        var model = new TaxJarSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        (settings.ApiKey, settings.ApiKeySecretName) = await _serviceProvider.ApplySecretAsync(TaxJarSettings.ProtectionPurpose, settings.StoredApiKey, model.ApiKey, context.Updater.ModelState, $"{Prefix}.{nameof(model.ApiKey)}", model.RemoveApiKey);

        settings.UseSandbox = model.UseSandbox;
        settings.Countries = [.. (model.Countries ?? string.Empty)
            .Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(CountryCodeUtility.IsCountryCode)
            .Select(CountryCodeUtility.Normalize)
            .Distinct(StringComparer.Ordinal)];

        // The provider reads the options when it works tax out; they are rebuilt once the settings are saved.
        _optionsUpdateNotifier.RequestUpdate<TaxJarOptions>();

        return Edit(site, settings, context);
    }
}

public class TaxJarSettingsViewModel
{
    public SecretInputViewModel ApiKey { get; set; }

    public bool RemoveApiKey { get; set; }

    public bool UseSandbox { get; set; }

    public string Countries { get; set; }

    [BindNever]
    public bool HasApiKey { get; set; }
}

/// <summary>
/// Settings › Commerce › TaxJar.
/// </summary>
public sealed class TaxJarAdminMenu : AdminNavigationProvider
{
    internal readonly IStringLocalizer S;

    public TaxJarAdminMenu(IStringLocalizer<TaxJarAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Settings"], settings => settings
                .Add(S["Commerce"], S["Commerce"].PrefixPosition(), commerce => commerce
                    .Add(S["TaxJar"], S["TaxJar"].PrefixPosition(), taxJar => taxJar
                        .Id("taxationTaxJar")
                        .Action("Index", "Admin", new RouteValueDictionary { { "area", "OrchardCore.Settings" }, { "groupId", TaxJarSettingsDisplayDriver.GroupId } })
                        .Permission(TaxationPermissions.ManageTaxation)
                        .LocalNav())));

        return ValueTask.CompletedTask;
    }
}
