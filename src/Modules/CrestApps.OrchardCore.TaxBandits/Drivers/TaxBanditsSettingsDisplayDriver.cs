using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.TaxBandits.Models;
using CrestApps.OrchardCore.TaxBandits.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.TaxBandits.Drivers;

/// <summary>
/// Settings › TaxBandits: the keys of the live console and those of the sandbox. A key is never shown again once saved.
/// </summary>
internal sealed class TaxBanditsSettingsDisplayDriver : SiteDisplayDriver<TaxBanditsSettings>
{
    private static readonly LocalizationSource _liveSource = LocalizationSource.Create<TaxBanditsSettingsDisplayDriver>("Live account");
    private static readonly LocalizationSource _sandboxSource = LocalizationSource.Create<TaxBanditsSettingsDisplayDriver>("Sandbox");
    private static readonly LocalizationSource _testSource = LocalizationSource.Create<TaxBanditsSettingsDisplayDriver>("Connection test");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _serviceProvider;

    public TaxBanditsSettingsDisplayDriver(IHttpContextAccessor httpContextAccessor, IAuthorizationService authorizationService, IServiceProvider serviceProvider)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _serviceProvider = serviceProvider;
    }

    protected override string SettingsGroupId
        => TaxBanditsConstants.SettingsGroupId;

    public override IDisplayResult Edit(ISite site, TaxBanditsSettings settings, BuildEditorContext context)
        => Combine(
            Initialize<TaxBanditsSettingsViewModel>("TaxBanditsSettingsLive_Edit", model => Populate(model, settings))
                .Location(l => l.Zone("Content", "1").Card(_liveSource, "10"))
                .RenderWhen(IsAllowedAsync)
                .OnGroup(SettingsGroupId),
            Initialize<TaxBanditsSettingsViewModel>("TaxBanditsSettingsSandbox_Edit", model => Populate(model, settings))
                .Location(l => l.Zone("Content", "2").Card(_sandboxSource, "20"))
                .RenderWhen(IsAllowedAsync)
                .OnGroup(SettingsGroupId),
            Initialize<TaxBanditsSettingsViewModel>("TaxBanditsSettingsTest_Edit", model => Populate(model, settings))
                .Location(l => l.Zone("Content", "3").Card(_testSource, "30"))
                .RenderWhen(async () => (settings.Live?.IsConfigured() == true || settings.Sandbox?.IsConfigured() == true) && await IsAllowedAsync())
                .OnGroup(SettingsGroupId));

    public override async Task<IDisplayResult> UpdateAsync(ISite site, TaxBanditsSettings settings, UpdateEditorContext context)
    {
        if (!await IsAllowedAsync())
        {
            return null;
        }

        var model = new TaxBanditsSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        settings.Live ??= new TaxBanditsKeySet();
        settings.Sandbox ??= new TaxBanditsKeySet();

        await ApplyAsync(settings.Live, model.Live, nameof(model.Live), context);
        await ApplyAsync(settings.Sandbox, model.Sandbox, nameof(model.Sandbox), context);

        return Edit(site, settings, context);
    }

    private async Task ApplyAsync(TaxBanditsKeySet keys, TaxBanditsKeySetViewModel model, string name, UpdateEditorContext context)
    {
        keys.ClientId = model.Remove || string.IsNullOrWhiteSpace(model.ClientId) ? null : model.ClientId.Trim();
        (keys.ClientSecret, keys.ClientSecretSecretName) = await _serviceProvider.ApplySecretAsync(
            TaxBanditsConstants.ProtectionPurpose, keys.StoredClientSecret, model.ClientSecret, context.Updater.ModelState, $"{Prefix}.{name}.{nameof(model.ClientSecret)}", model.Remove);
        (keys.UserToken, keys.UserTokenSecretName) = await _serviceProvider.ApplySecretAsync(
            TaxBanditsConstants.ProtectionPurpose, keys.StoredUserToken, model.UserToken, context.Updater.ModelState, $"{Prefix}.{name}.{nameof(model.UserToken)}", model.Remove);
    }

    private Task<bool> IsAllowedAsync()
        => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, TaxBanditsPermissions.ManageTaxBanditsSettings);

    private static void Populate(TaxBanditsSettingsViewModel model, TaxBanditsSettings settings)
    {
        Populate(model.Live, settings.Live ?? new TaxBanditsKeySet());
        Populate(model.Sandbox, settings.Sandbox ?? new TaxBanditsKeySet());
    }

    private static void Populate(TaxBanditsKeySetViewModel model, TaxBanditsKeySet keys)
    {
        model.ClientId = keys.ClientId;
        model.ClientSecret = keys.StoredClientSecret.ToInput();
        model.UserToken = keys.StoredUserToken.ToInput();
        model.IsConfigured = keys.IsConfigured();
    }
}
