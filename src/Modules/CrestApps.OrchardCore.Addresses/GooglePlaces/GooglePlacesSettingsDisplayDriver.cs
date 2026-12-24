using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using OrchardCore.DisplayManagement.Entities;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Secrets;
using OrchardCore.Settings;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Addresses.GooglePlaces;

/// <summary>
/// Settings › Address Suggestions: the Google Places key. The key is never shown again once saved; a blank field keeps
/// it.
/// </summary>
public sealed class GooglePlacesSettingsDisplayDriver : SiteDisplayDriver<GooglePlacesSettings>
{
    private static readonly LocalizationSource _googlePlacesSource = LocalizationSource.Create<GooglePlacesSettingsDisplayDriver>("Google Places");

    public const string GroupId = "address-suggestions";

    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;
    private readonly IServiceProvider _serviceProvider;

    internal readonly IStringLocalizer S;

    public GooglePlacesSettingsDisplayDriver(
        IHttpContextAccessor httpContextAccessor,
        IAuthorizationService authorizationService,
        IServiceProvider serviceProvider,
        IStringLocalizer<GooglePlacesSettingsDisplayDriver> stringLocalizer)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
        _serviceProvider = serviceProvider;
        S = stringLocalizer;
    }

    protected override string SettingsGroupId
        => GroupId;

    public override IDisplayResult Edit(ISite site, GooglePlacesSettings settings, BuildEditorContext context)
        => Initialize<GooglePlacesSettingsViewModel>("GooglePlacesSettings_Edit", model =>
        {
            model.ApiKey = settings.StoredApiKey.ToInput();
            model.HasApiKey = settings.StoredApiKey.IsSet;
        }).Location(l => l.Zone("Content", "1").Card(_googlePlacesSource, "10"))
        .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AddressPermissions.ManageAddressSuggestions))
        .OnGroup(SettingsGroupId);

    public override async Task<IDisplayResult> UpdateAsync(ISite site, GooglePlacesSettings settings, UpdateEditorContext context)
    {
        if (!await _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, AddressPermissions.ManageAddressSuggestions))
        {
            return null;
        }

        var model = new GooglePlacesSettingsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        (settings.ApiKey, settings.ApiKeySecretName) = await _serviceProvider.ApplySecretAsync(GooglePlacesSettings.ProtectionPurpose, settings.StoredApiKey, model.ApiKey, context.Updater.ModelState, $"{Prefix}.{nameof(model.ApiKey)}", model.RemoveApiKey);


        return Edit(site, settings, context);
    }
}

public class GooglePlacesSettingsViewModel
{
    public SecretInputViewModel ApiKey { get; set; }

    public bool RemoveApiKey { get; set; }

    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever]
    public bool HasApiKey { get; set; }
}
