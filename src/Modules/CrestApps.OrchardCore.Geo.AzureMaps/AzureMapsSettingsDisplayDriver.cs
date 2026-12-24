using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.Geo;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Secrets;
using OrchardCore.Settings;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Geo.AzureMaps;

/// <summary>
/// Adds the Azure Maps key to the Maps and Geocoding settings.
/// </summary>
public sealed class AzureMapsSettingsDisplayDriver : SiteDisplayDriver<AzureMapsSettings>
{
    private static readonly LocalizationSource _azureMapsSource = LocalizationSource.Create<AzureMapsSettingsDisplayDriver>("Azure Maps");

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AzureMapsSettingsDisplayDriver"/> class.
    /// </summary>
    /// <param name="httpContextAccessor">The HTTP context accessor.</param>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AzureMapsSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IServiceProvider serviceProvider,
        IStringLocalizer<AzureMapsSettingsDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _serviceProvider = serviceProvider;
    }

    /// <inheritdoc/>
    protected override string SettingsGroupId => GeoConstants.SettingsGroupId;

    /// <inheritdoc/>
    public override IDisplayResult Edit(ISite site, AzureMapsSettings settings, BuildEditorContext context)
        => Initialize<AzureMapsSettingsViewModel>("AzureMapsSettings_Edit", model =>
            {
                model.Key = settings.StoredKey.ToInput();
                model.HasKey = settings.StoredKey.IsSet;
            })
            .Location(l => l.Zone("Content", "5").Card(_azureMapsSource, "40"))
            .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, GeoPermissions.ManageGeoSettings))
            .OnGroup(SettingsGroupId);

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(ISite site, AzureMapsSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, GeoPermissions.ManageGeoSettings))
        {
            return null;
        }

        var model = new AzureMapsSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        (settings.Key, settings.KeySecretName) = await _serviceProvider.ApplySecretAsync(AzureMapsSettings.ProtectionPurpose, settings.StoredKey, model.Key, context.Updater.ModelState, $"{Prefix}.{nameof(model.Key)}", model.RemoveKey);


        return Edit(site, settings, context);
    }
}

/// <summary>
/// The Azure Maps key editor.
/// </summary>
public class AzureMapsSettingsViewModel
{
    /// <summary>
    /// Gets or sets a new key.
    /// </summary>
    public SecretInputViewModel Key { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to remove the key.
    /// </summary>
    public bool RemoveKey { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a key is saved.
    /// </summary>
    [BindNever]
    public bool HasKey { get; set; }
}
